param(
 [Parameter(Mandatory=$true)][string]$UnityExe,
 [Parameter(Mandatory=$true)][string]$AndroidTools
)
$ErrorActionPreference='Stop'
$project=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$scenario=Split-Path $project
$env:STEELSEAS_ANDROID_TOOLS=[IO.Path]::GetFullPath($AndroidTools)
foreach($build in @(
 @{Target='Win64';Method='BuildWindowsDemo';Log='windows-build.log'},
 @{Target='Android';Method='BuildAndroidDemo';Log='android-build.log'}
)) {
 $log=Join-Path $scenario $build.Log
 $process=Start-Process -FilePath $UnityExe -ArgumentList @('-batchmode','-nographics','-quit','-buildTarget',$build.Target,'-projectPath',('"'+$project+'"'),'-executeMethod',('SteelSeas.EditorTools.FinalDemoBuilder.'+$build.Method),'-logFile',('"'+$log+'"')) -WindowStyle Hidden -PassThru
 $process.WaitForExit()
 if($process.ExitCode -ne 0) {throw "Build failed: $($build.Target). See $log"}
}
