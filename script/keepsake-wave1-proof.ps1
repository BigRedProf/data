<#
.SYNOPSIS
	Clean-checkout proof for BigRedProf/data#152: BigRedProf.Data.Storage consumed as a real
	PackageReference, not a ProjectReference, proving real disk Vault + Chronicle keepsake media
	resource recovery through a bookmark.

.DESCRIPTION
	BigRedProf.Data.Storage carries IsPackable=false on every branch (the packaging decision is
	still open on BigRedProf/data#130, surfaced again by BigRedProf/digihouse#695): there is no
	NuGet artifact for a consumer like Digihouse to restore. This script resolves that seam with
	the smallest local build that does NOT touch that decision:

	1. It packs BigRedProf.Data.Core and BigRedProf.Data.Storage into a feed that lives only
	   under artifacts/ in THIS checkout (already gitignored, removed again at the end unless
	   -KeepFeed is passed). Storage is packed with an explicit -p:IsPackable=true passed ONLY to
	   this one project's own pack invocation below -- `task pack`, `task pack:local`, and CI's
	   pack step are untouched, so nothing here changes what ships from `src/Data.sln` as a whole
	   or what a `v*` tag publishes to nuget.org.
	2. It restores and runs tests/Storage.KeepsakeConsumer.Test against ONLY that feed (see the
	   NuGet.Config beside that project, which <clear />s every other source for that project).
	   That project is deliberately excluded from src/Data.sln and from this repository's central
	   package management -- it plays the part of an external consumer with no access to either.
	3. Nothing here is pushed, tagged, or published. Deleting the feed when it is no longer
	   needed is the whole point: nuget.org publication is the one-way door, this is not it.

.PARAMETER KeepFeed
	Leaves artifacts/keepsake-local-feed in place afterward instead of deleting it.
#>

[CmdletBinding()]
param(
	[switch] $KeepFeed
)

$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/common.ps1"

$repoRoot = Get-RepoRoot
Push-Location $repoRoot
$feed = Join-Path $repoRoot 'artifacts/keepsake-local-feed'
try
{
	if(Test-Path $feed)
	{
		Remove-Item -Recurse -Force $feed
	}
	New-Item -ItemType Directory -Path $feed -Force | Out-Null

	# rc.1 is REQUIRED, not decoration: NuGet compares prerelease identifiers as ASCII text, so a
	# plain "keepsake1.<stamp>" local build sorts BELOW "rc.1" and any consumer pinned to
	# >= 0.11.0-rc.1 (as Digihouse's siblings are, per BigRedProf/data#130/#151) rejects it with
	# NU1605. Logged the hard way on BigRedProf/digihouse#695.
	$stamp = (Get-Date).ToString('yyyyMMddHHmmss')
	$version = "0.11.0-rc.1.keepsake1.$stamp"

	Write-Step "Building Release ($version)"
	Invoke-Checked -Command 'dotnet' -Arguments @(
		'build', 'src/Data.sln',
		'-c', 'Release',
		'--nologo',
		"-p:MinVerVersionOverride=$version"
	)

	Write-Step "Packing BigRedProf.Data.Core into $feed"
	Invoke-Checked -Command 'dotnet' -Arguments @(
		'pack', 'src/Core/BigRedProf.Data.Core.csproj',
		'-c', 'Release',
		'-o', $feed,
		'--nologo',
		"-p:MinVerVersionOverride=$version"
	)

	Write-Step "Packing BigRedProf.Data.Storage (local-only; IsPackable stays false everywhere else -- #130 is still open) into $feed"
	Invoke-Checked -Command 'dotnet' -Arguments @(
		'pack', 'src/Storage/BigRedProf.Data.Storage.csproj',
		'-c', 'Release',
		'-o', $feed,
		'--nologo',
		"-p:MinVerVersionOverride=$version",
		'-p:IsPackable=true'
	)

	Write-Step "Restoring and testing tests/Storage.KeepsakeConsumer.Test against the local feed only"
	Invoke-Checked -Command 'dotnet' -Arguments @(
		'test', 'tests/Storage.KeepsakeConsumer.Test/BigRedProf.Data.Storage.KeepsakeConsumer.Test.csproj',
		'-c', 'Release',
		'--nologo',
		"-p:KeepsakeLocalFeedVersion=$version"
	)

	Write-Host ""
	Write-Host "[keepsake-wave1-proof] OK: $version"
	Write-Host "[keepsake-wave1-proof]   feed: $feed"
}
catch
{
	Write-Host ""
	Write-Host "[keepsake-wave1-proof] FAILED: $($_.Exception.Message)" -ForegroundColor Red
	exit 1
}
finally
{
	if(-not $KeepFeed -and (Test-Path $feed))
	{
		Remove-Item -Recurse -Force $feed
	}
	Pop-Location
}
