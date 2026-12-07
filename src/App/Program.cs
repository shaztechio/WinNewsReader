using System.Diagnostics;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Win32;
using Velopack;
using WinNewsReader.Core;

namespace WinNewsReader.App;

/// <summary>
/// The app's entry point, in place of the one WinUI generates, so two things can happen before any window: Velopack's
/// install, update and uninstall hooks, and handing a second launch (a <c>feed:</c> link, a theme file) to the app already running.
/// </summary>
public static class Program
{
	private const string UninstallRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\WinNewsReaderApp";
	private const string UninstallLauncherArgument = "--uninstall-launcher";

	[STAThread]
	public static int Main(string[] args)
	{
		if (args.Contains(UninstallLauncherArgument, StringComparer.Ordinal))
		{
			return LaunchUninstaller(args.Contains("--silent", StringComparer.Ordinal));
		}

		var isFirstRunAfterInstall = false;
		VelopackApp.Build()
			.OnAfterInstallFastCallback(_ => ShellRegistrationFor(register: true))
			.OnAfterUpdateFastCallback(_ => ShellRegistrationFor(register: true))
			.OnBeforeUninstallFastCallback(_ =>
			{
				SingleInstance.ShutdownRunningInstance(App.DataDirectory);
				ShellRegistrationFor(register: false);
			})
			.OnFirstRun(_ => isFirstRunAfterInstall = true)
			.Run();

		RegisterUninstallLauncher();
		WinRT.ComWrappersSupport.InitializeComWrappers();
		// Only one copy runs for a data folder; a second launch passes its arguments to the first and ends, unless it's a
		// different version or fresh install, in which case it asks before closing the running copy and taking over.
		var launch = LaunchArguments.From(args);
		if (!SingleInstance.TryBecomeFirst(App.DataDirectory, launch.Targets, isFirstRunAfterInstall))
		{
			return 0;
		}
		Application.Start(callback =>
		{
			SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
			new App(launch.Targets);
		});
		return 0;
	}

	private static void RegisterUninstallLauncher()
	{
		if (Environment.ProcessPath is not { } exePath)
		{
			return;
		}
		var updatePath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "Update.exe"));
		if (!File.Exists(updatePath))
		{
			return;
		}
		try
		{
			using var uninstall = Registry.CurrentUser.OpenSubKey(UninstallRegistryPath, writable: true);
			if (uninstall?.GetValue("InstallLocation") is not string installLocation
				|| !PathsEqual(installLocation, Path.GetDirectoryName(updatePath)!))
			{
				return;
			}
			uninstall.SetValue("UninstallString", $"\"{exePath}\" {UninstallLauncherArgument}");
			uninstall.SetValue("QuietUninstallString", $"\"{exePath}\" {UninstallLauncherArgument} --silent");
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
		{
			// Keep app startup independent of optional uninstall registry customization.
		}
	}

	private static bool PathsEqual(string left, string right)
	{
		return string.Equals(
			Path.TrimEndingDirectorySeparator(Path.GetFullPath(left)),
			Path.TrimEndingDirectorySeparator(Path.GetFullPath(right)),
			StringComparison.OrdinalIgnoreCase);
	}

	private static int LaunchUninstaller(bool silent)
	{
		SingleInstance.ShutdownRunningInstance(App.DataDirectory);
		var updatePath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "Update.exe"));
		if (!File.Exists(updatePath))
		{
			return 1;
		}
		var startInfo = new ProcessStartInfo(updatePath)
		{
			UseShellExecute = false,
			WorkingDirectory = Path.GetDirectoryName(updatePath)!,
		};
		startInfo.ArgumentList.Add("--uninstall");
		if (silent)
		{
			startInfo.ArgumentList.Add("--silent");
		}
		return Process.Start(startInfo) is null ? 1 : 0;
	}

	/// <summary>Writes or removes the registry entries for feed links and theme files, as Velopack runs the app during install and uninstall.</summary>
	private static void ShellRegistrationFor(bool register)
	{
		if (Environment.ProcessPath is not { } exe)
		{
			return;
		}
		using var software = Microsoft.Win32.Registry.CurrentUser.CreateSubKey("Software");
		if (register)
		{
			ShellRegistration.Register(software, exe);
		}
		else
		{
			ShellRegistration.Unregister(software);
		}
	}
}

/// <summary>What a launch asks for besides starting: the feed links and theme files in its arguments.</summary>
public sealed record LaunchArguments(IReadOnlyList<string> Targets)
{
	/// <summary>The arguments that aren't the app's own <c>--data</c> option and its folder.</summary>
	public static LaunchArguments From(IEnumerable<string> args)
	{
		var targets = new List<string>();
		var skipNext = false;
		foreach (var arg in args)
		{
			if (skipNext)
			{
				skipNext = false;
			}
			else if (arg == "--data")
			{
				skipNext = true;
			}
			else if (!arg.StartsWith("--", StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(arg))
			{
				targets.Add(arg);
			}
		}
		return new LaunchArguments(targets);
	}
}
