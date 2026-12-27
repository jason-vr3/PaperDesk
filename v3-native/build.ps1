param([switch]$Check, [switch]$Package)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
function Get-VerifiedDependency([string]$Name,[string]$Url,[string]$Hash) {
    $dest = Join-Path $PSScriptRoot 'deps'
    New-Item -ItemType Directory -Path $dest -Force | Out-Null
    $file = Join-Path $dest "$Name.zip"
    if (!(Test-Path -LiteralPath $file)) {
        Invoke-WebRequest -UseBasicParsing -Uri $Url -OutFile $file
    }
    if ((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $Hash) {throw "Checksum mismatch: $Name"}
    Expand-Archive -LiteralPath $file -DestinationPath "$dest\$Name" -Force
}
Get-VerifiedDependency 'itext' 'https://api.nuget.org/v3-flatcontainer/itextsharp/5.5.13.7/itextsharp.5.5.13.7.nupkg' 'BBD9C07623E9B6A8CC3D4EBEF8221531FEA088E393BCAB224D6B3F74197D8092'
Get-VerifiedDependency 'bc' 'https://api.nuget.org/v3-flatcontainer/bouncycastle.cryptography/2.7.0/bouncycastle.cryptography.2.7.0.nupkg' 'F091FFCCAB4D03993E660BACE277659A79DEE0972F54D7F1F4BD46D680966241'
Get-VerifiedDependency 'pdfium' 'https://files.pythonhosted.org/packages/fe/7f/8aa446529fa14523e5c18f89e823afc95526689f76a75efe68a82a10d850/pypdfium2-5.15.2-py3-none-win_amd64.whl' '74D1BACE34FB01C660D0B64344D5A4B7D276942B7C6623C88AB59EA21C5ACFBD'
$fx = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$refs = @('PresentationCore','PresentationFramework','WindowsBase') | ForEach-Object { "/r:$fx\WPF\$_.dll" }
$refs += @('/r:System.Xaml.dll','/r:System.Drawing.dll','/r:System.dll','/r:System.Core.dll','/r:System.Xml.dll','/r:System.IO.Compression.dll','/r:deps\itext\lib\net461\itextsharp.dll','/r:deps\bc\lib\net461\BouncyCastle.Cryptography.dll')
$dir = 'out\PaperDesk-Native'
New-Item -ItemType Directory -Path "$dir\licenses\iText","$dir\licenses\BouncyCastle","$dir\licenses\PDFium",'artifacts' -Force | Out-Null
Copy-Item -LiteralPath 'deps\itext\lib\net461\itextsharp.dll','deps\bc\lib\net461\BouncyCastle.Cryptography.dll','deps\pdfium\pypdfium2_raw\pdfium.dll','LICENSE','PaperDesk.Native.exe.config','README.md','NOTICE.md','VALIDATION.md' -Destination $dir -Force
Copy-Item -Path 'deps\itext\LICENSE.md','deps\itext\gnu-agpl-v3.0.md','deps\itext\notice.txt' -Destination "$dir\licenses\iText" -Force
Copy-Item -Path 'deps\bc\LICENSE.md' -Destination "$dir\licenses\BouncyCastle" -Force
Copy-Item -Path 'deps\pdfium\pypdfium2-5.15.2.dist-info\licenses\*','deps\pdfium\pypdfium2_raw\version.json' -Destination "$dir\licenses\PDFium" -Recurse -Force
& "$fx\csc.exe" /nologo /utf8output /codepage:65001 /platform:x64 /target:winexe /optimize+ /win32icon:PaperDesk.ico /win32manifest:app.manifest /resource:src\MainWindow.xaml,MainWindow.xaml /resource:PaperDesk.ico,PaperDesk.ico /out:"$dir\PaperDesk.Native.exe" $refs src\*.cs tests\SelfCheck.cs
if ($LASTEXITCODE) {throw 'C# compilation failed'}
if ($Check) {
    $run = Start-Process -FilePath "$dir\PaperDesk.Native.exe" -ArgumentList '--self-check', 'test-output' -WorkingDirectory $PSScriptRoot -WindowStyle Hidden -Wait -PassThru
    Get-Content 'test-output\report.txt' -Encoding UTF8
    if ($run.ExitCode -ne 0 -or !(Select-String -Path 'test-output\report.txt' -Pattern '^PASSED \d+ checks$' -Quiet)) {throw "Native self-check failed (exit $($run.ExitCode))"}
}
if ($Package) {
    # Package only known application files, even if someone exports a PDF into out\.
    $files = @('PaperDesk.Native.exe','PaperDesk.Native.exe.config','pdfium.dll','itextsharp.dll','BouncyCastle.Cryptography.dll','LICENSE','README.md','NOTICE.md','VALIDATION.md','licenses')
    $stage = Join-Path 'out' ([Guid]::NewGuid().ToString('N') + '\PaperDesk-Native')
    New-Item -ItemType Directory -Path $stage -Force | Out-Null
    try {
        foreach ($asset in $files) {Copy-Item -LiteralPath "$dir\$asset" -Destination $stage -Recurse}
        Compress-Archive -LiteralPath $stage -DestinationPath 'artifacts\PaperDesk-Native-v3.0-beta.3-Windows-x64.zip' -Force
    } finally {
        $parent = (Get-Item -LiteralPath $stage).Parent.FullName
        $out = (Resolve-Path -LiteralPath 'out').Path
        if ((Split-Path -Parent $parent) -eq $out -and (Split-Path -Leaf $parent) -match '^[0-9a-f]{32}$') {
            Remove-Item -LiteralPath $parent -Recurse -Force
        }
    }
    Compress-Archive -LiteralPath 'src','tests','LICENSE','NOTICE.md','README.md','VALIDATION.md','build.ps1','PaperDesk.ico','app.manifest','PaperDesk.Native.exe.config','.gitignore' -DestinationPath 'artifacts\PaperDesk-Native-v3.0-beta.3-source.zip' -Force
    Get-ChildItem 'artifacts\PaperDesk-Native-v3.0-beta.3-*.zip' | Get-FileHash -Algorithm SHA256 | ForEach-Object { $_.Hash + '  ' + (Split-Path -Leaf $_.Path) } | Set-Content 'artifacts\SHA256SUMS.txt' -Encoding ascii
}
