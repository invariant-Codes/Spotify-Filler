param(
    [switch]$Test
)

$ErrorActionPreference = "Stop"

$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
$SrcDir = Join-Path $Root "src"
$DistDir = Join-Path $Root "dist"
$FwDir = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$Csc = Join-Path $FwDir "csc.exe"
$WpfDir = Join-Path $FwDir "WPF"

if (-not (Test-Path $Csc)) {
    throw "Built-in .NET Framework C# compiler not found at: $Csc"
}

if (-not (Test-Path $DistDir)) {
    New-Item -ItemType Directory -Path $DistDir | Out-Null
}

# Generate a crisp multi-size app icon (.ico) programmatically using GDI+.
$IconPath = Join-Path $DistDir "spothush.ico"
Add-Type -AssemblyName System.Drawing
function New-SpotHushIcon([string]$OutPath) {
    $bmp = New-Object System.Drawing.Bitmap(256, 256)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)

    $bgBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 16, 20, 26))
    $g.FillEllipse($bgBrush, 10, 10, 236, 236)

    $ringPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 29, 185, 84), 16)
    $g.DrawEllipse($ringPen, 18, 18, 220, 220)

    $speakerPoints = [System.Drawing.PointF[]]@(
        (New-Object System.Drawing.PointF(68, 104)),
        (New-Object System.Drawing.PointF(98, 104)),
        (New-Object System.Drawing.PointF(136, 70)),
        (New-Object System.Drawing.PointF(136, 186)),
        (New-Object System.Drawing.PointF(98, 152)),
        (New-Object System.Drawing.PointF(68, 152))
    )
    $whiteBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::White)
    $g.FillPolygon($whiteBrush, $speakerPoints)

    $wavePen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 29, 185, 84), 15)
    $wavePen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $wavePen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawArc($wavePen, 144, 98, 36, 60, -55, 110)
    $g.DrawArc($wavePen, 158, 76, 52, 104, -55, 110)

    $pngStream = New-Object System.IO.MemoryStream
    $bmp.Save($pngStream, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngBytes = $pngStream.ToArray()

    # Write PNG-compressed ICO container (supported by Windows Vista+).
    $fs = [System.IO.File]::Create($OutPath)
    $bw = New-Object System.IO.BinaryWriter($fs)
    $bw.Write([uint16]0)           # Reserved
    $bw.Write([uint16]1)           # Image type: icon
    $bw.Write([uint16]1)           # Number of images
    $bw.Write([byte]0)             # Width (0 = 256)
    $bw.Write([byte]0)             # Height (0 = 256)
    $bw.Write([byte]0)             # Palette colors
    $bw.Write([byte]0)             # Reserved
    $bw.Write([uint16]1)           # Color planes
    $bw.Write([uint16]32)          # Bits per pixel
    $bw.Write([uint32]$pngBytes.Length)
    $bw.Write([uint32]22)          # Image offset
    $bw.Write($pngBytes)
    $bw.Flush()
    $bw.Close()
    $fs.Close()

    $pngStream.Dispose()
    $wavePen.Dispose()
    $whiteBrush.Dispose()
    $ringPen.Dispose()
    $bgBrush.Dispose()
    $g.Dispose()
    $bmp.Dispose()
}

New-SpotHushIcon -OutPath $IconPath

$AppOut = Join-Path $DistDir "SpotHush.exe"
$Manifest = Join-Path $Root "app.manifest"
$Sources = Get-ChildItem -Path $SrcDir -Filter "*.cs" | Sort-Object Name | ForEach-Object { $_.FullName }

$Refs = @(
    "/r:$WpfDir\PresentationFramework.dll",
    "/r:$WpfDir\PresentationCore.dll",
    "/r:$WpfDir\WindowsBase.dll",
    "/r:$FwDir\System.Xaml.dll",
    "/r:$FwDir\System.Windows.Forms.dll",
    "/r:$FwDir\System.Drawing.dll",
    "/r:$FwDir\System.Runtime.Serialization.dll",
    "/r:$FwDir\System.Xml.dll",
    "/r:$FwDir\System.Runtime.WindowsRuntime.dll",
    "/r:$FwDir\System.Core.dll"
)

Write-Host "Building SpotHush.exe..." -ForegroundColor Cyan
$BuildArgs = @(
    "/nologo",
    "/target:winexe",
    "/platform:anycpu",
    "/optimize+",
    "/out:$AppOut",
    "/win32manifest:$Manifest",
    "/win32icon:$IconPath"
) + $Refs + $Sources

& $Csc @BuildArgs
if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}

$SizeKB = [Math]::Round((Get-Item $AppOut).Length / 1KB, 1)
Write-Host "Built $AppOut ($SizeKB KB)" -ForegroundColor Green

if ($Test) {
    Write-Host "Building and running unit tests..." -ForegroundColor Cyan
    $TestOut = Join-Path $DistDir "SpotHush.Tests.exe"
    $CoreSources = @(
        (Join-Path $SrcDir "Models.cs"),
        (Join-Path $SrcDir "Storage.cs"),
        (Join-Path $SrcDir "StartupManager.cs"),
        (Join-Path $SrcDir "NativeMethods.cs"),
        (Join-Path $SrcDir "SpotifyWindowProbe.cs"),
        (Join-Path $SrcDir "AudioController.cs"),
        (Join-Path $SrcDir "SmtcProbe.cs"),
        (Join-Path $SrcDir "AdDetector.cs"),
        (Join-Path $SrcDir "LocalPlaylistManager.cs"),
        (Join-Path $Root "tests\AdDetectorTests.cs")
    )
    $TestRefs = @(
        "/r:$FwDir\System.Runtime.Serialization.dll",
        "/r:$FwDir\System.Xml.dll",
        "/r:$FwDir\System.Runtime.WindowsRuntime.dll",
        "/r:$FwDir\System.Core.dll"
    )
    $TestArgs = @(
        "/nologo",
        "/target:exe",
        "/platform:anycpu",
        "/out:$TestOut"
    ) + $TestRefs + $CoreSources

    & $Csc @TestArgs
    if ($LASTEXITCODE -ne 0) {
        throw "Test compilation failed with exit code $LASTEXITCODE"
    }

    & $TestOut
    if ($LASTEXITCODE -ne 0) {
        throw "One or more tests failed!"
    }
}
