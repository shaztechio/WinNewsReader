# Menu handler audit

Source audit on 2026-11-30, following issue #38. Covers all 71 XAML menu Click bindings (including the two toolbar flyout duplicates), 50 distinct named handlers, the generated menus and the native tray menu. Each handler was traced into its immediate view model or platform operation. All bindings resolve and all 13 OnMenuCommand Tags have dictionary entries.

This records code review, not an interactive pass or a guarantee against every platform, storage or runtime failure. Tests exercise Core/Store/sync code, not WinUI event delivery. Database failures in direct view model commands and WebView/runtime failures still require fault testing.

| Handler | Menu items | Source review |
| --- | --- | --- |
| `OnAbout` | About WinNewsReader | No sender cast; dialog goes through existing one-dialog gate. |
| `OnAddAccount` | Add Account… | Shared dialog gate prevents duplicate main-window dialogs; form catches login/save failures. |
| `OnAddNewsFeed` | Add WinNewsReader News Feed | Existing reporting boundary around subscription to the local account. |
| `OnCheckForUpdates` | Check for Updates… | Not-installed path returns; update check/download/install failures already caught. |
| `OnCleanUp` | Clean Up | View model checks hidden-read state before changing the list. |
| `OnCloseWindow` | Close Window | No sender cast; hides to tray when configured, otherwise closes. |
| `OnExport` | Export Subscriptions… | Account choice and cancellation checked; picker and export failures now share an outer reporting boundary. |
| `OnFindInArticle` | Find in Article… | Shows find bar; WebView find start checks readiness. |
| `OnFindNext` | Find Next | Shows find bar if empty; otherwise checks WebView readiness. |
| `OnFindPrevious` | Find Previous | Shows find bar if empty; otherwise checks WebView readiness. |
| `OnFullScreen` | Full Screen | No sender cast; toggles Overlapped/FullScreen presenter. |
| `OnHelp` | WinNewsReader Help | Constant HTTPS URL; browser launch now uses reporting wrapper. |
| `OnImport` | Import Subscriptions… | Account choice and cancellation checked; picker and import failures now share an outer reporting boundary. |
| `OnKeyboardShortcutsHelp` | Keyboard Shortcuts | Known Shortcuts utility key; no sender cast. |
| `OnMarkAllRead` | Mark All as Read | No selection returns immediately; empty change sets are ignored. |
| `OnMenuCommand` | All Unread, Article Search, Copy Article URL, Copy External URL, Exit, Info, Main Window, Mark Above as Read, Mark Below as Read, Mark Older Articles as Read, Starred, Today | All 13 Tags match dictionary keys; sender is pattern-matched. Copy operations now report clipboard failures; Info handles no selection. |
| `OnNewFeed` | New Feed… | No sender cast; clipboard read is guarded and subscription failures stay in the dialog. |
| `OnNewFolder` | New Folder… | No sender cast; creation errors now use the reporting boundary. |
| `OnNewWindow` | New Window | No sender cast; app event creates a window over shared accounts. |
| `OnNextUnread` | Next Unread | Navigation handles empty lists and wraps among feeds. |
| `OnOpenAppDataFolder` | Open App Data Folder | Directory creation and shell launch now covered by reporting boundary. |
| `OnOpenIconCache` | Open Icon Cache Folder | Directory creation and shell launch now covered by reporting boundary. |
| `OnOpenInBrowser` | Open in Browser | URL validation in view model; shell/browser launch failures now reported by window wrapper. |
| `OnOpenOriginalInApp` | Open Original in App | Feature, selection and URL guards; WebView initialization/navigation caught. |
| `OnOpenWebInspector` | Open Web Inspector | Checks WebView readiness before opening developer tools. |
| `OnPreferences` | Preferences… | No sender cast; reuses existing Preferences window. |
| `OnRebuildSearchIndex` | Rebuild Search Index | Existing reporting boundary around worker task. |
| `OnRedo` | Redo | Existing asynchronous error reporting; disabled when stack is empty. |
| `OnRefresh` | Refresh | No sender cast; IsRefreshing prevents overlapping refreshes; account implementations return refresh errors. |
| `OnReleaseNotes` | Release Notes | Constant HTTPS URL; browser launch now uses reporting wrapper. |
| `OnReportProblem` | Report a Problem | Constant HTTPS URL; browser launch now uses reporting wrapper. |
| `OnShare` | Share… | Empty links return; share setup failures now reported, callback failures use FailWithDisplayText, only HTTP(S) uses SetWebLink, failed opening unsubscribes callback. |
| `OnSortByField` | Date, Feed, Starred, Title, Unread | MenuFlyoutItem derives from FrameworkElement; all five Tags match ArticleSortField values. |
| `OnSortNewestFirst` | Newest Article on Top | Direct view model call; obsolete AppBarToggleButton cast removed by PR #41. |
| `OnSortOldestFirst` | Oldest Article on Top | Direct view model call; obsolete AppBarToggleButton cast removed by PR #41. |
| `OnSourceCode` | Source Code | Constant HTTPS URL; browser launch now uses reporting wrapper. |
| `OnToggleArticleJavaScript` | Enable JavaScript | No sender cast; view model controls the setting and rerender. |
| `OnToggleColumnLayout` | Use Column Layout | Sender is ToggleMenuFlyoutItem as cast; template and header resources exist. |
| `OnToggleGroupByFeed` | Group by Feed | Sender is ToggleMenuFlyoutItem as cast. |
| `OnToggleHideReadArticles` | Hide Read Articles | No sender cast; CanHideReadArticles prevents invalid/no sidebar selection. |
| `OnToggleHideReadFeeds` | Hide Read Feeds | No sender cast; changes settings and rebuilds sidebar. |
| `OnToggleRead` | Mark as Read/Unread | Empty article selection returns without changing status. |
| `OnToggleReaderView` | Show Reader View | View model checks selected article URL; extraction errors use its failure state. |
| `OnToggleSidebar` | Show Sidebar | No sender cast; works from both menu and toolbar. |
| `OnToggleStarred` | Mark as Starred/Unstarred | Empty article selection returns without changing status. |
| `OnToggleStatusBar` | Show Status Bar | Sender is ToggleMenuFlyoutItem as cast. |
| `OnToggleToolbar` | Show Toolbar | No sender cast; updates visibility and checked state from settings. |
| `OnUndo` | Undo | Existing asynchronous error reporting; disabled when stack is empty. |
| `OnUtilityWindow` | Account Stats, Activity Log, Current Activity, Dinosaurs, Error Log | Pattern-matched sender Tag; all five Tags map to intended utility windows. |
| `OnWebsite` | Website | Constant HTTPS URL; browser launch now uses reporting wrapper. |

## Generated menus

| Builder / callback | Source review |
| --- | --- |
| FillThemeMenu / FillTextSizeMenu | Captures theme name or enum value; no sender cast. Five text sizes use defined values. Install-file picker now reports failures; Open Themes Folder uses the generated action boundary. |
| SidebarEmptySpaceMenu | New Feed and New Folder now return Tasks to the generated action boundary rather than discarding them. |
| FillSidebarMenu / FillMultiSidebarMenu | Feed/folder/account branches gate required objects; move destinations capture the correct account/folder; delete is confirmed. Sync and async generated actions now report exceptions. Notification/reader toggles capture their own controls. |
| OnSidebarMenuOpening / OnStatusActionsMenuOpening / OnStatusThemeMenuOpening | All are attached to MenuFlyout.Opening, matching their MenuFlyout cast. Missing target/selection is checked. |
| OnArticleMenuOpening | MenuFlyout cast matches event source; missing article target returns. Single/multiple selection, URL availability and unread/starred subsets checked. Generated actions use the same reporting boundary. |
| SystemTray.ShowMenu | Native command IDs 1/2 dispatch Open/Exit through DispatcherQueue after native callback returns; cancelled selection does nothing; native menu is destroyed in finally. |

## Validation and remaining UI checks

- XML/source inventory: all 71 bindings resolve; all 13 dispatch Tags resolve; sender casts and five sort Tags inspected against XAML.
- `dotnet test`: 875 passed, none failed or skipped.
- x64 Release build succeeded using command-only `-p:NoWarn=CsWinRT1032`; the unrelated SDK diagnostic remains unsuppressed in project files.
- Interactive checks are still pending: use the menu audit section in MANUAL-TEST-CHECKLIST.md. Real account operations, denied storage/clipboard access, unavailable shell/share services and WebView failure paths were not exercised by this source audit.
