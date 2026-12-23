# Builds the shader and particle bundle and copies it to Assets/whitechristmas; with -Santa only the glitter of the
# sleigh, to Assets/santafx.
param([switch]$Santa)
$ErrorActionPreference = 'Stop'
$unity = 'C:\Program Files\Unity\Hub\Editor\2022.3.32f1\Editor\Unity.exe'
$project = $PSScriptRoot
$log = Join-Path $project 'build.log'
$p = Start-Process -FilePath $unity -ArgumentList @('-batchmode', '-quit', '-projectPath', "`"$project`"",
    '-executeMethod', $(if ($Santa) { 'BuildChristmasBundle.GoSanta' } else { 'BuildChristmasBundle.Go' }), '-logFile', "`"$log`"") -PassThru -Wait
Select-String -Path $log -Pattern 'WC_|error CS|Shader error|An error occurred' | ForEach-Object { $_.Line } | Select-Object -Unique
Write-Output "exit $($p.ExitCode)"
exit $p.ExitCode
