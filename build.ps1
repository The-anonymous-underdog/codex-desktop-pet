$ErrorActionPreference='Stop'
$framework=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if(!(Test-Path (Join-Path $framework 'csc.exe'))){
    $framework=Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319'
}
Push-Location $PSScriptRoot
try{
    New-Item -ItemType Directory -Force 'bin' | Out-Null
    $options=@(
        '/nologo','/target:winexe','/codepage:65001','/out:bin\CodexDesktopPet.exe',
        '/win32manifest:app.manifest','/win32icon:Assets\desktop-pet.ico',
        '/resource:Assets\desktop-pet.png,CodexDesktopPet.desktop-pet.png',
        "/reference:$framework\WPF\PresentationCore.dll",
        "/reference:$framework\WPF\PresentationFramework.dll",
        "/reference:$framework\WPF\WindowsBase.dll",
        '/reference:System.Xaml.dll','/reference:System.Windows.Forms.dll',
        '/reference:System.Drawing.dll','Program.cs'
    )
    & (Join-Path $framework 'csc.exe') @options
    if($LASTEXITCODE -ne 0){
        throw "C# compiler exited with code $LASTEXITCODE"
    }
}finally{
    Pop-Location
}
