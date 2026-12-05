# Windows 0.10.1: dark scrollbars

The history rows and reader were dark, but their nonclient Windows scrollbars
retained the light system appearance. The new shared native-window theme covers
the sidebar list, history reader, compact settings and Ask AI response control.
It leaves native scroll geometry, hit testing, keyboard scrolling and accessibility
in Windows, and preserves the system rendering when High Contrast is enabled.
No model, transcription or formatting behavior changes.

The fix uses the native `DarkMode_Explorer` theme through `SetWindowTheme`.
Do not replace it with painting onto `GetWindowDC`: an immediate pixel read can
pass while the desktop compositor still shows the original light scrollbar.
The actual application window was checked on the user desktop before and after
mouse-wheel scrolling, in addition to the automated control checks.

When opening a GUI for the user, use the interactive desktop, outside the isolated
build session. A running process and passing isolated smoke test do not establish
that the user can see the application. Verify the visible window before reporting
that it has opened.

Run `powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\Run-ScrollbarTests.ps1`
on an interactive Windows desktop. It checks the actual nonclient track color
with overflowing list, panel and RichTextBox controls, selection/scroll position,
resizing and handle recreation. The application smoke test also checks settings,
history navigation, layout and shutdown. These are local Windows checks; they do
not establish behavior on every Windows build or display configuration.

Publish the rebuilt Windows installer as a patch release tagged `v0.10.1`.
Existing installations need to install the updated build to receive desktop fixes.
The website selects the newest available Windows release asset automatically.
The Mac packages do not need rebuilding for a Windows-only scrollbar fix.
