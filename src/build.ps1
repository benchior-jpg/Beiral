$fw = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$md = 'C:\Windows\System32\WinMetadata'
$out = Join-Path (Split-Path $PSScriptRoot) 'Beiral.exe'
$refs = @(
    "$fw\WPF\PresentationCore.dll", "$fw\WPF\PresentationFramework.dll", "$fw\WPF\WindowsBase.dll",
    "$fw\System.Xaml.dll", "$fw\System.Windows.Forms.dll", "$fw\System.Web.Extensions.dll",
    "$fw\System.Runtime.dll", "$fw\System.Runtime.InteropServices.WindowsRuntime.dll",
    "$md\Windows.UI.winmd", "$md\Windows.Foundation.winmd", "$md\Windows.ApplicationModel.winmd", "$md\Windows.Media.winmd"
) | ForEach-Object { "/reference:$_" }
& "$fw\csc.exe" /nologo /target:winexe /optimize+ /utf8output /codepage:65001 "/out:$out" $refs "$PSScriptRoot\Beiral.cs" "$PSScriptRoot\Settings.cs"
exit $LASTEXITCODE

