# Publie une version : powershell -ExecutionPolicy Bypass -File deploy\release.ps1
# Le mod ne peut pas être compilé par GitHub, qui n'a pas le jeu : l'installeur est construit ici,
# puis ajouté au commit du tag seulement, pour ne pas alourdir la branche main. GitHub fait le reste.
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot)
function Run { & $args[0] $args[1..($args.Count - 1)]; if ($LASTEXITCODE) { throw "Echec : $args" } }

$version = ([xml](Get-Content Directory.Build.props -Raw)).Project.PropertyGroup.Version
$info = (Get-Content src\Mod\Info.json -Raw | ConvertFrom-Json).Version
if ($version -ne $info) { throw "Versions differentes : $version (Directory.Build.props) et $info (Info.json)." }
if (git status --porcelain) { throw 'Des fichiers ne sont pas enregistres dans git : faites un commit.' }
if ((git branch --show-current) -ne 'main') { throw 'Passez sur la branche main.' }
if (git tag -l "v$version") { throw "La version $version existe deja : changez-la dans Directory.Build.props et src\Mod\Info.json." }

Run dotnet test tests/Server.Tests
Run dotnet build src/Installer -c Release
Run git push origin main
# Un index temporaire : le dossier de travail et la branche main ne bougent pas.
$env:GIT_INDEX_FILE = Join-Path $env:TEMP 'tournoidelom-release.index'
try {
    Run git read-tree HEAD
    Run git add --force dist/TournoiDelom-Installer.exe
    $tree = Run git write-tree
    $commit = Run git commit-tree $tree -p HEAD -m "Release $version"
}
finally {
    Remove-Item $env:GIT_INDEX_FILE -ErrorAction SilentlyContinue
    Remove-Item Env:GIT_INDEX_FILE
}
Run git tag "v$version" $commit
Run git push origin "v$version"
Write-Host "Version $version envoyee. Dans quelques minutes : https://github.com/dotCore-off/adofai-multiplayer/releases"
