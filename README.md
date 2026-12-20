# Capture

Capture, annotate and search screenshots with Windows OCR.

## Download

[![Download Capture for Windows x64](download.svg)](https://github.com/Yung1sclan/Capture/releases/latest/download/Capture.exe)

Download `Capture.exe` and run it on Windows 10 (2004 or later) or Windows 11 x64. .NET is included. The executable is unsigned.

Keep companion EXEs in the same dedicated folder with their original download names to enable app shortcuts.

[Release notes and SHA-256](https://github.com/Yung1sclan/Capture/releases/latest)

## Build and run

To reproduce the portable build, run `./publish.ps1` with the .NET 8 SDK in PowerShell 7. The result is `bin/Capture.exe`.

Use Windows 10 (2004 or newer) or Windows 11, the .NET 8 SDK and PowerShell 7. Run `./build.ps1` from the repository root.

To launch companion apps, build their repositories alongside this one using the folder names in the [app directory](https://github.com/Yung1sclan/Apps). You can also place their output folders together under Apps.

Open `Apps\Capture\Capture.exe`. Keep the files in its folder together. To add desktop and Start menu shortcuts run `./install.ps1`. Run `./install.ps1 -Remove` before moving the folder.

## Using Capture

Press **Ctrl + Shift + S** while Capture is open to select a region. Esc cancels. Window captures the visible rectangle, including anything obscuring it. Fullscreen includes all displays. Import adds a local copy. For Scroll, select the scrolling content without fixed headers, scroll down about half a page, then click Append. Repeat and choose Finish. Leave at least 20% overlap. If the alignment is ambiguous, scroll back a little or use a region with more detail.

Search uses local Windows OCR and filenames. Screenshots and extracted text are stored in `%LocalAppData%\Interrupted\Capture`. Read text lets you correct or copy the result. Pin makes a floating reference. DropZone opens a shelf with the file, and Convert opens Universal Converter. Edit offers annotations, undo, redo, blur, a solid cover and a HEX/RGB picker. For private information use Cover and share only the edited copy. Saving a copy retains the original and its OCR text until you remove them from history.

## Testing

Run `./test.ps1` after building. Generated test files stay under Tests.

[All apps](https://github.com/Yung1sclan/Apps) · [HK Grotesk license](HKGrotesk-OFL.txt) · [Inter license](Inter-LICENSE.txt)
