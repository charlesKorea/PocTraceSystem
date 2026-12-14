# 레거시 진입점. 실제 스탬프는 build\stamp-version.ps1 (Core/UI/Web BeforeBuild).
param(
    [Parameter(Mandatory = $false)][string]$Dir,
    [switch]$Bump
)
$repo = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot "..\.."))
& (Join-Path $repo "build\stamp-version.ps1") -RepoRoot $repo -Bump:$Bump
