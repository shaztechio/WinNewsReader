using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using WinNewsReader.App.ViewModels;
using WinNewsReader.Core;
using WinNewsReader.Core.ArticleRendering;

namespace WinNewsReader.App;

public partial class App : Application
{
	private readonly IReadOnlyList<string> _launchTargets;

	/// <summary>Where crash reports are kept, until the reader has looked at them.</summary>
	public static string CrashDirectory => Path.Combine(DataDirectory, "Crashes");

	public App(IReadOnlyList<string> launchTargets)
	{
		_launchTargets = launchTargets;
		InitializeComponent();
		// An unhandled exception ends the app, but first leaves a report for the next start to offer.
		UnhandledException += (_, e) => LogCrash(e.Exception);
		AppDomain.CurrentDomain.UnhandledException += (_, e) => LogCrash(e.ExceptionObject as Exception);
		// Unpackaged, WebView2 would otherwise keep its profile next to the executable, which may not be writable.
		Environment.SetEnvironmentVariable("WEBVIEW2_USER_DATA_FOLDER", Path.Combine(DataDirectory, "WebView2"));
	}

	/// <summary>
	/// <c>%LOCALAPPDATA%\WinNewsReader</c>, or the folder after <c>--data</c>: settings, <c>accounts.json</c>, the local
	/// account in <c>OnThisPC\</c> (shared with the <c>wnr</c> CLI) and sync accounts in <c>Accounts\</c>.
	/// </summary>
	public static string DataDirectory { get; } = DataDirectoryFromCommandLine()
		?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinNewsReader");

	private static string? DataDirectoryFromCommandLine()
	{
		var commandLine = Environment.GetCommandLineArgs();
		var index = Array.IndexOf(commandLine, "--data");
		return index >= 0 && index + 1 < commandLine.Length ? Path.GetFullPath(commandLine[index + 1]) : null;
	}

	private FeedDownloader _downloader = null!;
	private FaviconDownloader _favicons = null!;
	private AccountManager _accounts = null!;
	private AppSettings _settings = null!;
	private string _settingsPath = "";
	private ArticleThemes _themes = null!;
	private ArticleThemeInstaller _themeInstaller = null!;
	private ArticleExtractor _extractor = null!;
	private readonly ActivityLog _activity = new();
	private readonly List<MainWindow> _windows = [];
	private SystemTray? _tray;
	private bool _exiting;

	public void UpdateSystemTray()
	{
		_tray?.Dispose();
		_tray = null;
		if (_settings.CloseToSystemTray && !_exiting && _windows.FirstOrDefault() is { } owner)
		{
			try { _tray = new SystemTray(owner, RestoreTrayWindows, ExitAllWindows); }
			catch (System.ComponentModel.Win32Exception)
			{
				// Never hide windows without a working way to restore them.
				foreach (var window in _windows) window.BringToFront();
			}
		}
		else if (!_exiting)
		{
			foreach (var window in _windows.Where(w => !w.AppWindow.IsVisible)) window.BringToFront();
		}
	}

	private void RestoreTrayWindows()
	{
		foreach (var window in _windows) window.BringToFront();
	}

	internal bool HideWindowToTray(MainWindow window)
	{
		if (_exiting || !_settings.CloseToSystemTray || _tray is not { IsAvailable: true }) return false;
		window.AppWindow.Hide();
		return true;
	}

	private void ExitAllWindows()
	{
		_exiting = true;
		_tray?.Dispose();
		_tray = null;
		foreach (var window in _windows.ToList()) window.Close();
	}

	private static void LogCrash(Exception? exception)
	{
		if (exception is null)
		{
			return;
		}
		try
		{
			CrashLog.Write(CrashDirectory, exception, UpdateService.CurrentVersion, DateTimeOffset.Now);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			// Nowhere to write it; the app is going down anyway.
		}
	}

	/// <summary>
	/// What a launch asked for: a <c>feed:</c> link opens Add Feed with its address, and a theme file installs. A later launch
	/// passes its arguments here from <see cref="SingleInstance"/>; with none, the window just comes forward.
	/// </summary>
	private void HandleLaunch(IReadOnlyList<string> targets)
	{
		if (_windows.FirstOrDefault() is not { } window)
		{
			return;
		}
		var handled = false;
		foreach (var target in targets)
		{
			if (File.Exists(target) && (target.EndsWith(ShellRegistration.ThemeExtension, StringComparison.OrdinalIgnoreCase)
				|| target.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) || target.EndsWith(".plist", StringComparison.OrdinalIgnoreCase)))
			{
				window.InstallThemeFile(target);
				handled = true;
			}
			else if (DroppedUrl.Feed(target) is { } url)
			{
				window.OpenFeedLink(url);
				handled = true;
			}
		}
		if (!handled)
		{
			window.BringToFront();
		}
	}

	protected override void OnLaunched(LaunchActivatedEventArgs args)
	{
		WebView2Runtime.EnsureInstalled();
		_downloader = new FeedDownloader();
		_favicons = new FaviconDownloader(_downloader, Path.Combine(DataDirectory, "Favicons"));
		_accounts = new AccountManager(DataDirectory, _downloader, new WindowsCredentialStore());
		_accounts.LoadAll();
		_settingsPath = Path.Combine(DataDirectory, "settings.json");
		// Settings used to sit next to the local database.
		var oldSettingsPath = Path.Combine(DataDirectory, LocalAccount.LocalAccountId, "settings.json");
		if (!File.Exists(_settingsPath) && File.Exists(oldSettingsPath))
		{
			File.Move(oldSettingsPath, _settingsPath);
		}
		_settings = AppSettings.Load(_settingsPath);
		AddDefaultFeedsOnFirstLaunch(_accounts.LocalAccount, _settings, _settingsPath);
		// NetNewsWire's themes ship with the app; the reader's own go in the Themes folder.
		_themes = new ArticleThemes(Path.Combine(AppContext.BaseDirectory, "ArticleRendering", "Resources"), Path.Combine(DataDirectory, "Themes"));
		_themeInstaller = new ArticleThemeInstaller(_themes, _downloader);
		_extractor = new ArticleExtractor(_downloader);
		var window = OpenWindow(isPrimary: true);
		UpdateSystemTray();
		StartNotifications(window.ViewModel, window);
		window.Activate();
		var dispatcher = window.DispatcherQueue;
		SingleInstance.Launched += targets => dispatcher.TryEnqueue(() => HandleLaunch(targets));
		SingleInstance.OnExitRequested(() => dispatcher.TryEnqueue(ExitAllWindows));
		// Once the window is up: what the launch was asked to open, then last time's crash report and the update check.
		window.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
		{
			HandleLaunch(_launchTargets);
			_ = window.StartupChecksAsync();
		});
	}

	/// <summary>A main window over the shared accounts. Windows after the first start empty, a little below and to the right of the last.</summary>
	private MainWindow OpenWindow(bool isPrimary)
	{
		var viewModel = new MainViewModel(_accounts, _favicons, _themes, _themeInstaller, _extractor, _settings, _settingsPath, _activity, isPrimary);
		var window = new MainWindow(viewModel);
		if (!isPrimary && _windows.LastOrDefault() is { } previous)
		{
			var bounds = previous.AppWindow;
			window.AppWindow.MoveAndResize(new Windows.Graphics.RectInt32(bounds.Position.X + 32, bounds.Position.Y + 32, bounds.Size.Width, bounds.Size.Height));
		}
		_windows.Add(window);
		window.NewWindowRequested += (_, _) => OpenWindow(isPrimary: false).Activate();
		window.ExitRequested += (_, _) => ExitAllWindows();
		window.AppWindow.Closing += (_, args) =>
		{
			args.Cancel = HideWindowToTray(window);
		};
		window.Closed += (_, _) => OnWindowClosed(window);
		return window;
	}

	private void OnWindowClosed(MainWindow window)
	{
		_tray?.Dispose();
		_tray = null;
		_windows.Remove(window);
		UpdateSystemTray();
		if (_windows.Count == 0)
		{
			_accounts.Dispose();
			_downloader.Dispose();
			SingleInstance.Release();
		}
		else if (window.ViewModel.IsPrimary)
		{
			// The window the app opened with is gone; another takes over the refresh timer and notifications.
			var next = _windows[0];
			next.BecomePrimary();
			StartNotifications(next.ViewModel, next);
		}
	}

	/// <summary>New-article notifications, cleared when the window closes, since their buttons work only while it's open.</summary>
	private static void StartNotifications(MainViewModel viewModel, MainWindow window)
	{
		var notifications = new NewArticleNotifications(viewModel, window.DispatcherQueue);
		notifications.Invoked += (action, accountId, articleId) =>
		{
			viewModel.HandleNotification(action, accountId, articleId);
			if (action == NotificationAction.Open)
			{
				window.BringToFront();
			}
		};
		viewModel.AccountsChanged += (_, _) => notifications.WatchAccounts();
		try
		{
			notifications.Start();
		}
		catch (Exception ex) when (ex is COMException or UnauthorizedAccessException)
		{
			// Notifications are a nicety; the reader works without them.
			return;
		}
		window.Closed += (_, _) => notifications.Stop();
	}

	/// <summary>
	/// NetNewsWire's first-run feeds (parity row AC-13), from its <c>DefaultFeeds.opml</c>. Only for an empty account,
	/// and only once, so someone who deletes them all doesn't get them back. The launch refresh then fetches them.
	/// </summary>
	private static void AddDefaultFeedsOnFirstLaunch(LocalAccount account, AppSettings settings, string settingsPath)
	{
		if (settings.AddedDefaultFeeds)
		{
			return;
		}
		if (account.Store.GetFeeds().Count == 0)
		{
			account.ImportOpml(Path.Combine(AppContext.BaseDirectory, "Assets", "DefaultFeeds.opml"));
		}
		settings.AddedDefaultFeeds = true;
		settings.Save(settingsPath);
	}
}
