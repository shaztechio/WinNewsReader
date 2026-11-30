# Manual test checklist

The rows in [parity-matrix.md](parity-matrix.md) marked **Unchecked** are built but have only been tested by the author, or not driven in the real app. This list turns them into steps to do by hand, plus the real-account checks for the sync services. Tick a box when it works. When a row is confirmed, change its status in the matrix from Unchecked to Done and update the counts at the top.

Run the app from a build (`dotnet build src/App`, then the exe in `src/App/bin/Debug/net10.0-windows10.0.19041.0/win-x64/`), or install the latest test release. Use `--data <folder>` to point it at a throwaway data folder so your real feeds stay untouched.

## Menu handler audit

The [source audit](MENU-HANDLER-AUDIT.md) inventories all named and generated menu handlers. These interactive checks are still pending; a source review and the Core tests do not verify WinUI event delivery.

- [ ] On a disposable profile with no article selected, invoke every enabled File, Edit, View, Go, Article, Window and Help command. Cancel file pickers and dialogs; confirm no crash or unintended change.
- [ ] With feeds and articles present, repeat every command in the audit inventory, including all five sort fields, themes, text sizes, single/multiple selection and the already checked toggles.
- [ ] Exercise sidebar feed/folder/account/multiple-selection menus, empty sidebar space, article menus, status gear/theme menus and tray Open/Exit. Confirm destructive operations only in the disposable profile.
- [ ] Check New Folder, OPML import/export and theme installation with invalid files or unwritable destinations. Confirm errors appear instead of closing the app.
- [ ] Check Copy commands with unavailable clipboard access, browser/folder commands when shell launch fails, and Share with missing, malformed and non-HTTP article URLs. Confirm errors are reported; repeat Share after an opening failure.
- [ ] Repeat relevant actions on a real sync account, including offline/failed authentication; check empty feeds and cancelled account dialogs.

## Article sort menu regression (#38)

- [ ] With a feed selected, choose View → Oldest Article on Top, then Newest Article on Top: neither crashes, articles reorder by date, and exactly one sort item is checked. Repeat by clicking the already checked item.
- [ ] Repeat in column layout and with a The Old Reader feed. Restart the app and confirm the selected date order persists.

## NetNewsWire 7.3 theme media (#32)

Verified on 2026-11-10 using the PR #33 Debug build in WebView2, a disposable profile, and a localhost JSON Feed with generated PNG artwork, WAV audio and MP4 video. All three rows passed in Light and Dark appearance. The both-tags theme was installed through the app; the two fallback themes were added through the profile’s Themes folder. No visual defects found. These checks cover rendering and placement, not playback or remote media availability.

- [x] In the default theme, check a video with a poster, a podcast with artwork, and an image-only article: main media precedes the text and is not repeated after it.
- [x] Check a short untitled post: its images follow the text. Media already embedded in the body is not repeated.
- [x] Install a theme with both media tags, one with only `[[enclosures]]`, and one with neither: media renders once in the requested positions, or after the body for older themes. Check light and dark appearance.

## Close to System Tray (Windows preference)

- [x] Unread badges confirmed working by the reader after the tray badge and taskbar restore fixes (2026-11-10).

- [ ] With unread articles, enable the preference: taskbar and tray both show the badge; check number (including 99+), dot, Hide and zero unread.
- [ ] Hide and restore repeatedly without changing the unread count: the taskbar badge returns each time. Change the count while hidden: the tray badge updates and the restored taskbar shows the current value.

- [ ] On a fresh profile and an existing settings file without the preference, it is off; closing the last window quits.
- [ ] Enable it in General: one tray icon appears immediately and the preference persists after restarting.
- [ ] X, Alt+F4 and File → Close Window hide the main window and remove its taskbar button; minimize still uses the taskbar.
- [ ] While hidden, automatic refresh and article notifications continue; opening an article notification restores the window.
- [ ] Click the tray icon and use its Open WinNewsReader menu item: restore hidden/minimized windows, preserving maximized placement.
- [ ] File → Exit and tray Exit fully quit, including with several hidden windows; the icon disappears.
- [ ] Disable the preference from another window’s Preferences: all hidden main windows return and the icon disappears.
- [ ] Launch again while hidden: the existing window returns. Restart Explorer while hidden: the tray icon returns.

## YouTube embedding regression

- [x] Article embed playback confirmed by hand with [Six Colors: Designing Mac apps for touch and multitouch](https://sixcolors.com/link/2026/10/designing-mac-apps-for-touch-and-multitouch/) (2026-10-31).
- [ ] With JavaScript enabled, play a YouTube channel feed video and an article's embedded YouTube video without Error 153 (including youtube-nocookie.com).
- [ ] Repeat with an article large enough to use the file fallback; confirm playback and that disabling JavaScript still disables article scripts.

## 1. Sync accounts against the real services

The sync code is tested only against fake servers, so each real service needs one pass. Use a spare account where you can.

For each of **Feedbin, NewsBlur, The Old Reader, BazQux, FreshRSS** (File → Add Account…):

- [ ] Wrong password shows an error in the sheet and adds nothing
- [ ] Right password adds the account, with its feeds and folders in the sidebar
- [ ] Refresh brings articles; unread counts match the service's own site
- [ ] Mark an article read here, refresh the service's site: it is read there too
- [ ] Star an article here: starred there; star one there, refresh here: starred here
- [ ] Mark one unread on the site, refresh: unread here
- [ ] Subscribe to a new feed (with a folder): it appears on the site
- [ ] Rename a feed; rename a folder: both changed on the site
- [ ] Move a feed to another folder: moved on the site
- [ ] Remove a feed; remove a folder: gone from the site
- [ ] Preferences → Accounts → Edit: change the name, then the password; the account keeps its feeds
- [ ] Remove the account: its data and saved password go (check Credential Manager)
- [ ] Add the same login twice: refused

Service-specific:

- [ ] Feedbin: a feed in two folders shows in both; copying a feed to a second folder works; removing it from one folder keeps the other
- [ ] NewsBlur: leave the app idle for a long time, then refresh: it logs in again without asking
- [ ] The Old Reader: removing a folder with feeds unsubscribes them (the label may remain on the site)
- [ ] FreshRSS: a title with `&` or `<` reads correctly

## 2. Things that need a mouse

- [ ] **SB-04** Drag a feed to a folder, between folders, and to another account; drag a folder to another account (moves with its feeds)
- [ ] **SB-05** Drag a link or a feed address from a browser onto a sidebar row: the Add Feed sheet picks that row's account and folder
- [ ] **SB-09** Double-click a feed opens its home page; with `DoubleClickFeedMarksRead` in settings.json it marks all read instead (**PR-17**)
- [ ] **SB-10** Right-click empty sidebar space: New Feed and New Folder
- [ ] **SB-14** Ctrl+click and Shift+click several sidebar rows: right-click offers Mark All as Read and Delete
- [ ] **TL-09** Drag one article to a browser (opens the link); drag several (lines of text)
- [ ] **MW-04** Hover a link in an article: its address shows in the status bar

## 3. Sidebar and feeds

- [ ] **SB-06** F2 (and Rename…) edits the name in place; Enter commits, Esc cancels
- [ ] **SB-07** Delete asks first; Ctrl+Z brings it back
- [ ] **FD-01** New Feed with nothing selected offers the account and folder last used (needs a second account to be a real test)
- [ ] **FD-04** Import Subscriptions with two accounts: it asks which; into a sync account it subscribes feed by feed
- [ ] **FD-05** Export Subscriptions with two accounts: it asks which; the file re-imports to the same tree

## 4. Article view and other windows

- [ ] **AV-03** Double-click a real `.nnwtheme` file: it installs and shows in View → Article Theme
- [ ] **AV-09** An article with footnotes: clicking a footnote opens a popover
- [ ] **UW-01** Current Activity shows a refresh while it is running
- [ ] **UW-03** Error Log shows a feed that fails to parse (subscribe to a page that isn't a feed)
- [ ] **NT-03** With the app installed: click a new-article toast; it opens the article, including when the app was not running

## 5. Keyboard shortcuts

Press each with the right window focused. Menu items already work; this checks the keys.

- [ ] Ctrl+Alt+N new window · Ctrl+W close window · Ctrl+0 main window
- [ ] Ctrl+Z / Ctrl+Y (and Ctrl+Shift+Z) undo and redo
- [ ] Ctrl+Shift+C copy article URL · Ctrl+Alt+C copy external URL
- [ ] Ctrl+F find in article · F3 / Shift+F3 next and previous match
- [ ] Ctrl+Alt+T show or hide the toolbar · F11 full screen
- [ ] Ctrl+Alt+K mark above as read · Ctrl+Shift+K mark below as read
- [ ] Ctrl+Right open in browser (article focused) · Ctrl+Shift+Right open inverted
- [ ] Ctrl+6, Ctrl+7, Ctrl+8, Ctrl+9 Dinosaurs, Current Activity, Activity Log, Error Log

## 6. Preferences and hidden settings

- [ ] **PR-11** Preferences → Advanced and Help → Check for Updates… check the update feed (needs an installed copy; see [RELEASING.md](RELEASING.md))
- [ ] **PR-16** `ArticleTitleInWindowTitle` in settings.json puts the article title in the window title
- [ ] **PR-18** `SuppressRefreshOnLaunch` stops the refresh at launch

## 7. Installer (a real install of Setup.exe)

The installer is unsigned, so SmartScreen warns first.

- [ ] Setup.exe installs per user, bootstraps WebView2 if missing, and starts the app
- [ ] The app appears in Apps and Features and in the Start menu; uninstall removes it and its registry entries but leaves `%LOCALAPPDATA%\WinNewsReader`
- [ ] `feed:` and `feeds:` links, and `.nnwtheme` files, open in the app; it appears under Default apps
- [ ] A second launch hands over to the running window instead of opening another
- [ ] An update published later is found, downloaded and applied

## 7b. Microsoft Store package (see [packaging/windows/README.md](../packaging/windows/README.md))

- [ ] A `-LocalTest` MSIX, signed with a test certificate and trusted, installs with `Add-AppxPackage` and the window loads
- [ ] Feeds can be added and read, and the data is kept after a restart
- [ ] Help → Check for Updates says the Store installs updates
- [ ] The Windows App Certification Kit passes on the installed package

## 8. Layout checks added recently

- [ ] View → Use Column Layout: the table runs across the top and the article is below, both full width; dragging the bar changes the table's height; turning it off restores the three panes
- [ ] Status bar: the gear has an arrow and opens the selection's menu; the theme button is on the right, shows the theme's name and an arrow, and its menu changes the theme
- [ ] The menu bar's File, Edit, View, Go, Article, Window and Help menus match [the shortcuts in the matrix](parity-matrix.md)
