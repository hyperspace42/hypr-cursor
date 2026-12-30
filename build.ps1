$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$version='1.0.2903.40'
$package='.deps/webview2.nupkg'
New-Item -ItemType Directory -Force .deps,build | Out-Null
if (!(Test-Path -LiteralPath $package)) {
    Invoke-WebRequest "https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/$version/microsoft.web.webview2.$version.nupkg" -OutFile $package -UseBasicParsing
}
if ((Get-FileHash $package -Algorithm SHA256).Hash -ne 'EF128016DD1E51C59178C827ED5B8AA3322C57AFA8675D930F8109505542AD74') {
    throw 'Unexpected WebView2 package hash'
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip=[IO.Compression.ZipFile]::OpenRead((Resolve-Path $package))
$resources=@('/resource:ui/index.html,studio','/resource:src/App/app.ico,icon','/resource:ui/tools.txt,tools','/resource:ui/marks.json,marks')
$resources+=@('/resource:ui/replay.html,replay','/resource:ui/en.json,english','/resource:src/Adobe/ae-fingerprints.txt,ae-fingerprints')
$refs=@('/r:System.Windows.Forms.dll','/r:System.Drawing.dll','/r:System.Web.Extensions.dll','/r:Accessibility.dll',
    '/r:System.IO.Compression.dll','/r:Microsoft.VisualBasic.dll')
$refs+="/lib:$env:SystemRoot\Microsoft.NET\Framework64\v4.0.30319\WPF"
$refs+=@('/r:WindowsBase.dll','/r:UIAutomationClient.dll','/r:UIAutomationTypes.dll')
try {
    foreach ($item in @('lib/net462/Microsoft.Web.WebView2.Core.dll','lib/net462/Microsoft.Web.WebView2.WinForms.dll',
        'runtimes/win-x64/native/WebView2Loader.dll','LICENSE.txt','NOTICE.txt')) {
        $entry=$zip.GetEntry($item)
        $path=Join-Path "$PSScriptRoot/.deps" $entry.Name
        [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,$path,$true)
        if ($item.StartsWith('lib/')) { $refs+="/r:$path" }
        $resources+="/resource:$path,$($entry.Name)"
    }
} finally { $zip.Dispose() }
node.exe ui/build.cjs
if ($LASTEXITCODE) {throw 'Failed to build settings UI'}
$compiler=Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $compiler /nologo /target:winexe /platform:x64 /unsafe /optimize+ /codepage:65001 /win32manifest:src/App/app.manifest /win32icon:src/App/app.ico '/out:build/hypr Cursor.exe' @refs @resources '/recurse:src\*.cs' '/recurse:tests\*.cs'
if ($LASTEXITCODE) {throw 'Compilation failed'}
Get-Item -LiteralPath 'build/hypr Cursor.exe' | Select-Object Name,Length
