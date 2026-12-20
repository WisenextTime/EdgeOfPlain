#Requires -Version 5.1

<#
.SYNOPSIS
    Exports a Release build of the Edge of Plain client.

.DESCRIPTION
    Publishes EdgeOfPlain.Client for win-x64 as a framework-dependent application,
    so the .NET runtime itself is NOT copied: the target machine must have the
    .NET 11 runtime installed (Microsoft.NETCore.App 11.x).

    Every managed dependency is moved into a Libs folder and the generated
    <assembly>.deps.json is rewritten so the .NET host resolves those assemblies
    from Libs. The following files stay next to the executable:

      * the application host          (EdgeOfPlain.Client.exe)
      * the entry assembly            (EdgeOfPlain.Client.dll)
      * referenced project assemblies (EdgeOfPlain.Core.dll, EdgeOfPlain.Content.Base.dll, EdgeOfPlain.Net.dll)
      * the dependency manifest       (*.deps.json) and runtime configuration
      * native CSFML/SFML libraries   (csfml-*.dll, sfml-*.dll, msvcp140*.dll, ...)

    Project assemblies are resolved by the host relative to the application base
    and native libraries are resolved by the operating system relative to the
    executable, so both groups must stay in the application root.

.PARAMETER OutputDirectory
    Destination folder. It is deleted and recreated on every run.
    Defaults to <repo>/Export.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\src\EdgeOfPlain.Client\export.ps1

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\src\EdgeOfPlain.Client\export.ps1 -OutputDirectory 'D:\Builds\EdgeOfPlain'
#>
[CmdletBinding()]
param(
	[string] $OutputDirectory
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$scriptRoot = $PSScriptRoot

if (-not $scriptRoot)
{
	$scriptRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
}

$repoRoot = Split-Path -Parent (Split-Path -Parent $scriptRoot)

if (-not $OutputDirectory)
{
	$OutputDirectory = Join-Path $repoRoot '.export/windows-x64/'
}

$assemblyName = 'EdgeOfPlain.Client'
$projectPath = Join-Path $scriptRoot "$assemblyName.csproj"
$runtimeIdentifier = 'win-x64'

$outputPath = [System.IO.Path]::GetFullPath($OutputDirectory)
$libsPath = Join-Path $outputPath 'Libs'

Write-Host "Publishing $assemblyName ($runtimeIdentifier, framework-dependent)..." -ForegroundColor Cyan

if (Test-Path -LiteralPath $outputPath)
{
	Remove-Item -LiteralPath $outputPath -Recurse -Force
}

New-Item -ItemType Directory -Path $outputPath -Force | Out-Null

& dotnet publish $projectPath `
	--configuration Release `
	--runtime $runtimeIdentifier `
	--self-contained false `
	--output $outputPath `
	-p:DebugType=none `
	-p:GenerateDocumentationFile=false `
	--nologo

if ($LASTEXITCODE -ne 0)
{
	Remove-Item -LiteralPath $outputPath -Recurse -Force
	throw "dotnet publish failed with exit code $LASTEXITCODE."
}

# ---------------------------------------------------------------------------
# Read the dependency manifest.
# ---------------------------------------------------------------------------

$depsPath = Join-Path $outputPath "$assemblyName.deps.json"

if (-not (Test-Path -LiteralPath $depsPath))
{
	throw "The dependency manifest '$depsPath' was not generated."
}

$deps = Get-Content -LiteralPath $depsPath -Raw | ConvertFrom-Json

# ---------------------------------------------------------------------------
# Decide which DLLs must stay in the application root.
# ---------------------------------------------------------------------------

$keepInRoot = @{}
$keepInRoot["$assemblyName.dll"] = $true

foreach ($targetProperty in $deps.targets.PSObject.Properties)
{
	foreach ($libraryProperty in $targetProperty.Value.PSObject.Properties)
	{
		$libraryName = $libraryProperty.Name
		$libraryTarget = $libraryProperty.Value
		$isProject = $false

		$libraryEntry = $deps.libraries.PSObject.Properties[$libraryName]

		if ($null -ne $libraryEntry)
		{
			$isProject = $libraryEntry.Value.type -eq 'project'
		}

		foreach ($section in 'runtime', 'native', 'runtimeTargets')
		{
			$sectionProperty = $libraryTarget.PSObject.Properties[$section]

			if ($null -eq $sectionProperty)
			{
				continue
			}

			foreach ($assetProperty in $sectionProperty.Value.PSObject.Properties)
			{
				$isNativeAsset = $section -eq 'native'

				if ($section -eq 'runtimeTargets')
				{
					$assetType = $assetProperty.Value.PSObject.Properties['assetType']
					$isNativeAsset = ($null -ne $assetType) -and ($assetType.Value -eq 'native')
				}

				# Project assemblies are resolved relative to the application base,
				# native libraries by the operating system, from the executable
				# directory. Both must never move into Libs.
				if ($isProject -or $isNativeAsset)
				{
					$keepInRoot[[System.IO.Path]::GetFileName($assetProperty.Name)] = $true
				}
			}
		}
	}
}

# ---------------------------------------------------------------------------
# Move the remaining managed assemblies into Libs.
# ---------------------------------------------------------------------------

New-Item -ItemType Directory -Path $libsPath -Force | Out-Null

$movedAssemblies = @{}

foreach ($file in Get-ChildItem -LiteralPath $outputPath -File -Filter '*.dll')
{
	if ($keepInRoot.ContainsKey($file.Name))
	{
		continue
	}

	Move-Item -LiteralPath $file.FullName -Destination (Join-Path $libsPath $file.Name)

	$movedAssemblies[$file.Name] = $true
}

# ---------------------------------------------------------------------------
# Point the dependency manifest at Libs for the relocated assemblies.
# ---------------------------------------------------------------------------

$patchedAssets = 0

foreach ($targetProperty in $deps.targets.PSObject.Properties)
{
	foreach ($libraryProperty in $targetProperty.Value.PSObject.Properties)
	{
		foreach ($section in 'runtime', 'runtimeTargets')
		{
			$sectionProperty = $libraryProperty.Value.PSObject.Properties[$section]

			if ($null -eq $sectionProperty)
			{
				continue
			}

			$relocated = [ordered]@{}

			foreach ($assetProperty in $sectionProperty.Value.PSObject.Properties)
			{
				$fileName = [System.IO.Path]::GetFileName($assetProperty.Name)

				if (-not $movedAssemblies.ContainsKey($fileName))
				{
					$relocated[$assetProperty.Name] = $assetProperty.Value
					continue
				}

				$newPath = "Libs/$fileName"
				$asset = $assetProperty.Value
				$localPath = $asset.PSObject.Properties['localPath']

				if ($null -ne $localPath)
				{
					$localPath.Value = $newPath
				}

				$relocated[$newPath] = $asset
				$patchedAssets++
			}

			$libraryProperty.Value.PSObject.Properties[$section].Value = $relocated
		}
	}
}

$json = ConvertTo-Json $deps -Depth 100
[System.IO.File]::WriteAllText($depsPath, $json, (New-Object System.Text.UTF8Encoding($false)))

# ---------------------------------------------------------------------------
# Final touches and summary.
# ---------------------------------------------------------------------------

Get-ChildItem -LiteralPath $outputPath -Recurse -File -Filter '*.pdb' | Remove-Item -Force

# The client creates this folder on demand; shipping an empty one makes the
# layout obvious for mod authors.
New-Item -ItemType Directory -Path (Join-Path $outputPath 'Mods') -Force | Out-Null

# ---------------------------------------------------------------------------
# Bundle the map editor next to the client, in Tools/MapEditor.
# ---------------------------------------------------------------------------

$editorProjectPath = Join-Path $repoRoot 'tools\mapEditor\EdgeOfPlain.MapEditor.csproj'
$editorOutputPath = Join-Path $outputPath 'Tools\MapEditor'

Write-Host "Publishing map editor ($runtimeIdentifier, framework-dependent)..." -ForegroundColor Cyan

New-Item -ItemType Directory -Path $editorOutputPath -Force | Out-Null

& dotnet publish $editorProjectPath `
	--configuration Release `
	--runtime $runtimeIdentifier `
	--self-contained false `
	--output $editorOutputPath `
	-p:DebugType=none `
	-p:GenerateDocumentationFile=false `
	--nologo

if ($LASTEXITCODE -ne 0)
{
	Remove-Item -LiteralPath $outputPath -Recurse -Force
	throw "dotnet publish of the map editor failed with exit code $LASTEXITCODE."
}

Get-ChildItem -LiteralPath $editorOutputPath -Recurse -File -Filter '*.pdb' | Remove-Item -Force

$rootFiles = Get-ChildItem -LiteralPath $outputPath -File
$libFiles = Get-ChildItem -LiteralPath $libsPath -File
$totalBytes = (Get-ChildItem -LiteralPath $outputPath -Recurse -File | Measure-Object -Property Length -Sum).Sum

Write-Host ''
Write-Host "Exported to: $outputPath" -ForegroundColor Green
Write-Host ("  root: {0} file(s), Libs: {1} file(s), {2} manifest entries relocated, {3:N1} MB total" -f `
		$rootFiles.Count, $libFiles.Count, $patchedAssets, ($totalBytes / 1MB))
Write-Host "  entry: $assemblyName.exe (requires the .NET 11 runtime on the target machine)"
Write-Host "  editor: Tools\MapEditor\EdgeOfPlain.MapEditor.exe"

$hasRuntime = & dotnet --list-runtimes 2>$null | Select-String -Pattern '^Microsoft\.NETCore\.App 11\.'

if (-not $hasRuntime)
{
	Write-Warning 'Microsoft.NETCore.App 11.x is not installed on this machine; the exported build will not start here.'
}
