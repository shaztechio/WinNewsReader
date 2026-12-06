using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using WinNewsReader.Core;

namespace WinNewsReader.App;

/// <summary>
/// One running copy per data folder. The first to start listens on a named pipe; a later launch connects, sends what it was
/// asked to open (a <c>feed:</c> link or a theme file), and exits, so double-clicking a feed link in a browser reaches the
/// window already open instead of starting a second copy. When a different version or freshly installed copy launches, it asks
/// before closing the running instance and taking over.
/// </summary>
public static class SingleInstance
{
	private static readonly TimeSpan GracefulExitTimeout = TimeSpan.FromSeconds(3);
	private static readonly TimeSpan KillWaitTimeout = TimeSpan.FromSeconds(3);

	private static Mutex? _mutex;
	private static string? _dataDirectory;
	private static CancellationTokenSource? _listenerCts;
	private static Action? _exitHandler;
	private static volatile bool _exitRequested;

	/// <summary>Raised on a background thread with the arguments of a later launch.</summary>
	public static event Action<IReadOnlyList<string>>? Launched;

	/// <summary>Registers the handler called when an installer, uninstaller, or newer copy asks this instance to exit cleanly.</summary>
	public static void OnExitRequested(Action handler)
	{
		_exitHandler = handler;
		if (_exitRequested)
		{
			handler();
		}
	}

	private static string NameFor(string dataDirectory)
	{
		var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(dataDirectory).ToLowerInvariant())))[..16];
		return "WinNewsReader-" + hash;
	}

	/// <summary>
	/// True if this copy owns the data folder and should carry on; false if another copy owns it (and has been handed the
	/// launch targets, or the user chose to keep it running).
	/// </summary>
	public static bool TryBecomeFirst(string dataDirectory, IReadOnlyList<string> targets, bool isFirstRunAfterInstall = false)
	{
		var name = NameFor(dataDirectory);
		var current = new InstanceInfo(Environment.ProcessId, Environment.ProcessPath ?? "", UpdateService.CurrentVersion);
		var mutex = new Mutex(initiallyOwned: true, @"Local\" + name, out var first);
		if (first)
		{
			BecomeOwner(mutex, dataDirectory, name, current);
			return true;
		}

		var running = FindRunningInstance(dataDirectory, current.ExecutablePath);
		if (!SingleInstanceProtocol.ShouldPromptToReplace(current, running, isFirstRunAfterInstall))
		{
			mutex.Dispose();
			Send(name, SingleInstanceMessage.SerializeLaunch(targets));
			return false;
		}

		if (!ConfirmReplace(SingleInstanceProtocol.ReplacePromptMessage(current, running)))
		{
			mutex.Dispose();
			return false;
		}

		Send(name, SingleInstanceMessage.SerializeExit());
		var acquired = TryWaitForMutex(mutex, GracefulExitTimeout);
		if (!acquired)
		{
			var target = running ?? FindRunningInstance(dataDirectory, current.ExecutablePath);
			if (target is not null)
			{
				KillProcess(target.ProcessId);
			}
			acquired = TryWaitForMutex(mutex, KillWaitTimeout);
		}

		if (acquired)
		{
			BecomeOwner(mutex, dataDirectory, name, current);
			return true;
		}

		mutex.Dispose();
		return false;
	}

	/// <summary>
	/// Closes any running WinNewsReader instance for <paramref name="dataDirectory"/> (and any other copy running from this
	/// install folder) without prompting. Called from Velopack's uninstall hook so no tray process lingers after uninstall.
	/// </summary>
	public static void ShutdownRunningInstance(string dataDirectory)
	{
		var name = NameFor(dataDirectory);
		using var mutex = new Mutex(initiallyOwned: true, @"Local\" + name, out var first);
		var acquired = first;
		if (!first)
		{
			var running = FindRunningInstance(dataDirectory, Environment.ProcessPath ?? "");
			Send(name, SingleInstanceMessage.SerializeExit());
			acquired = TryWaitForMutex(mutex, GracefulExitTimeout);
			if (!acquired)
			{
				var target = running ?? FindRunningInstance(dataDirectory, Environment.ProcessPath ?? "");
				if (target is not null)
				{
					KillProcess(target.ProcessId);
				}
				acquired = TryWaitForMutex(mutex, KillWaitTimeout);
			}
		}
		if (acquired)
		{
			try { mutex.ReleaseMutex(); }
			catch (ApplicationException) { }
		}

		if (Environment.ProcessPath is { } exePath && Path.GetDirectoryName(exePath) is { } installDir)
		{
			KillProcessesInDirectory(installDir);
		}

		var recorded = InstanceInfo.Read(dataDirectory);
		if (recorded is not null && !IsWinNewsReaderProcessAlive(recorded.ProcessId))
		{
			InstanceInfo.DeleteIfOwned(dataDirectory, recorded.ProcessId);
		}
	}

	/// <summary>Releases the single-instance lock and removes the metadata file during normal shutdown.</summary>
	public static void Release()
	{
		_listenerCts?.Cancel();
		_listenerCts?.Dispose();
		_listenerCts = null;
		if (_dataDirectory is not null)
		{
			InstanceInfo.DeleteIfOwned(_dataDirectory, Environment.ProcessId);
			_dataDirectory = null;
		}
		if (_mutex is not null)
		{
			try { _mutex.ReleaseMutex(); }
			catch (ApplicationException) { }
			_mutex.Dispose();
			_mutex = null;
		}
	}

	private static void BecomeOwner(Mutex mutex, string dataDirectory, string name, InstanceInfo current)
	{
		_mutex = mutex;
		_dataDirectory = dataDirectory;
		_exitRequested = false;
		InstanceInfo.Write(dataDirectory, current);
		_listenerCts = new CancellationTokenSource();
		var token = _listenerCts.Token;
		_ = Task.Run(() => ListenAsync(name, token));
	}

	private static bool TryWaitForMutex(Mutex mutex, TimeSpan timeout)
	{
		try
		{
			return mutex.WaitOne(timeout);
		}
		catch (AbandonedMutexException)
		{
			// The previous owner was terminated without releasing the mutex; this thread now owns it.
			return true;
		}
	}

	private static InstanceInfo? FindRunningInstance(string dataDirectory, string currentExecutablePath)
	{
		var recorded = InstanceInfo.Read(dataDirectory);
		if (recorded is not null && recorded.ProcessId != Environment.ProcessId && IsWinNewsReaderProcessAlive(recorded.ProcessId))
		{
			return recorded;
		}

		// Older builds (before instance.json) still hold the mutex; locate the running WinNewsReader process directly.
		InstanceInfo? fallback = null;
		foreach (var process in Process.GetProcessesByName("WinNewsReader"))
		{
			try
			{
				if (process.Id == Environment.ProcessId || process.HasExited)
				{
					continue;
				}
				var path = TryGetExecutablePath(process);
				var version = TryGetFileVersion(path);
				var candidate = new InstanceInfo(process.Id, path, version);
				if (fallback is null || (!string.IsNullOrEmpty(path) && !string.Equals(path, currentExecutablePath, StringComparison.OrdinalIgnoreCase)))
				{
					fallback = candidate;
				}
			}
			catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
			{
				// Access denied or process exited between enumeration and inspection.
			}
			finally
			{
				process.Dispose();
			}
		}
		return fallback;
	}

	private static bool IsWinNewsReaderProcessAlive(int processId)
	{
		try
		{
			using var process = Process.GetProcessById(processId);
			return !process.HasExited && string.Equals(process.ProcessName, "WinNewsReader", StringComparison.OrdinalIgnoreCase);
		}
		catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception)
		{
			return false;
		}
	}

	private static string TryGetExecutablePath(Process process)
	{
		try
		{
			return process.MainModule?.FileName ?? "";
		}
		catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
		{
			return "";
		}
	}

	private static string TryGetFileVersion(string executablePath)
	{
		if (string.IsNullOrEmpty(executablePath) || !File.Exists(executablePath))
		{
			return "";
		}
		try
		{
			var info = FileVersionInfo.GetVersionInfo(executablePath);
			var product = SingleInstanceProtocol.NormalizeVersion(info.ProductVersion);
			if (product.Length > 0)
			{
				return product;
			}
			return info.FileMajorPart > 0 || info.FileMinorPart > 0 || info.FileBuildPart > 0
				? $"{info.FileMajorPart}.{info.FileMinorPart}.{info.FileBuildPart}"
				: "";
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			return "";
		}
	}

	private static void KillProcess(int processId)
	{
		if (processId == Environment.ProcessId)
		{
			return;
		}
		try
		{
			using var process = Process.GetProcessById(processId);
			if (!process.HasExited && string.Equals(process.ProcessName, "WinNewsReader", StringComparison.OrdinalIgnoreCase))
			{
				process.Kill();
				process.WaitForExit((int)KillWaitTimeout.TotalMilliseconds);
			}
		}
		catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception)
		{
			// Already exited or inaccessible.
		}
	}

	private static void KillProcessesInDirectory(string directory)
	{
		var normalizedDir = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
		foreach (var process in Process.GetProcessesByName("WinNewsReader"))
		{
			try
			{
				if (process.Id == Environment.ProcessId || process.HasExited)
				{
					continue;
				}
				var exePath = TryGetExecutablePath(process);
				var exeDir = string.IsNullOrEmpty(exePath) ? null : Path.GetDirectoryName(exePath);
				if (exeDir is not null && string.Equals(Path.GetFullPath(exeDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), normalizedDir, StringComparison.OrdinalIgnoreCase))
				{
					process.Kill();
					process.WaitForExit((int)KillWaitTimeout.TotalMilliseconds);
				}
			}
			catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception)
			{
				// Already exited or inaccessible.
			}
			finally
			{
				process.Dispose();
			}
		}
	}

	private static void Send(string name, string payload)
	{
		try
		{
			using var client = new NamedPipeClientStream(".", name, PipeDirection.Out, PipeOptions.CurrentUserOnly);
			client.Connect(3000);
			using var writer = new StreamWriter(client, Encoding.UTF8);
			writer.Write(payload);
		}
		catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException)
		{
			// The first copy may be shutting down; there's nothing more to do.
		}
	}

	private static async Task ListenAsync(string name, CancellationToken cancellationToken)
	{
		while (!cancellationToken.IsCancellationRequested)
		{
			try
			{
				await using var server = new NamedPipeServerStream(name, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
				await server.WaitForConnectionAsync(cancellationToken);
				using var reader = new StreamReader(server, Encoding.UTF8);
				var message = SingleInstanceMessage.Parse(await reader.ReadToEndAsync(cancellationToken));
				if (message is null)
				{
					continue;
				}
				if (message.Command == SingleInstanceCommand.Exit)
				{
					_exitRequested = true;
					_exitHandler?.Invoke();
					return;
				}
				Launched?.Invoke(message.Targets);
			}
			catch (OperationCanceledException)
			{
				return;
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
			{
				// A connection that broke off is ignored; the next launch can still get through.
			}
		}
	}

	private static bool ConfirmReplace(string message)
	{
		const uint MbYesNo = 0x00000004;
		const uint MbIconQuestion = 0x00000020;
		const uint MbSetForeground = 0x00010000;
		const uint MbTopMost = 0x00040000;
		const int IdYes = 6;
		return MessageBoxW(0, message, "WinNewsReader", MbYesNo | MbIconQuestion | MbSetForeground | MbTopMost) == IdYes;
	}

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern int MessageBoxW(nint hWnd, string text, string caption, uint type);
}
