<#
.SYNOPSIS
  Gera o SDK local do Solid Edge: inventario do typelib (api.json) + docs/sdk/.

.DESCRIPTION
  1. Acha a pasta Program do Solid Edge instalado (ou use -ProgramDir).
  2. Acha as type libraries EMBUTIDAS em .dll/.exe/.dcx (PropAuto.dll, SEScreenCapture.dll...),
     varrendo HKCR\TypeLib pelas entradas que apontam para a instalacao.
  3. Roda o ApiDump da skill (le os typelibs com REGKIND_NONE; nao precisa do SE aberto nem de licenca)
     e grava api.json + typelibs.json na pasta do inventario: SOLID_EDGE_COM_DATA, ou ~\.solid-edge-com
     (quem decide e o tools\apiq.py --inventory-dir; fora do AppData, que o Python da Store virtualiza).
     A skill vem do repo solid-edge-skills: clone ao lado do AutoEDM ou plugin instalado.
  4. Roda tools\build_sdk.py, que escreve docs\sdk\ (uma pagina por objeto, com descricao oficial,
     assinatura com direcao, notas medidas e link da pagina da Siemens).
  Nada disso vai para o git: e gerado por maquina e por versao do SE.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File tools\build-sdk.ps1
#>
[CmdletBinding()]
param(
    [string]$ProgramDir,
    [switch]$SkipDump
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$py = Get-Command python -ErrorAction SilentlyContinue
if (-not $py) { $py = Get-Command py -ErrorAction Stop }
# a skill mora no repo solid-edge-skills (clone vizinho ou plugin instalado); tools\apiq.py sabe achar
$skill = & $py.Source (Join-Path $root 'tools\apiq.py') --skill-dir
if ($LASTEXITCODE -ne 0 -or -not $skill) { throw "Skill solid-edge-com nao encontrada (ver tools\apiq.py)." }
# fora da skill (o cache do plugin e trocado a cada atualizacao); a pasta vem do apiq.py, para o
# PowerShell e o Python concordarem
$inventory = & $py.Source (Join-Path $root 'tools\apiq.py') --inventory-dir
if ($LASTEXITCODE -ne 0 -or -not $inventory) { throw "Pasta do inventario nao resolvida (ver tools\apiq.py)." }
$apiJson = Join-Path $inventory 'api.json'

if (-not $SkipDump) {
    if (-not $ProgramDir) {
        $candidates = @()
        foreach ($k in 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\Edge.exe') {
            $p = (Get-ItemProperty $k -ErrorAction SilentlyContinue).'(default)'
            if ($p) { $candidates += (Split-Path -Parent $p) }
        }
        $candidates += Get-ChildItem 'C:\Program Files\Siemens' -Directory -Filter 'Solid Edge*' -ErrorAction SilentlyContinue |
            Sort-Object Name -Descending | ForEach-Object { Join-Path $_.FullName 'Program' }
        $ProgramDir = $candidates | Where-Object { Test-Path (Join-Path $_ 'framewrk.tlb') } | Select-Object -First 1
    }
    if (-not $ProgramDir -or -not (Test-Path (Join-Path $ProgramDir 'framewrk.tlb'))) {
        throw "Nao achei a pasta Program do Solid Edge. Passe -ProgramDir 'C:\Program Files\Siemens\Solid Edge 2026\Program'."
    }
    Write-Host "Solid Edge: $ProgramDir"

    # typelibs embutidas: HKCR\TypeLib\{libid}\{versao}\{lcid}\win64 -> arquivo na instalacao que nao e .tlb
    $installRoot = (Split-Path -Parent $ProgramDir).TrimEnd('\')
    $embedded = New-Object System.Collections.Generic.SortedSet[string]([StringComparer]::OrdinalIgnoreCase)
    Get-ChildItem 'Registry::HKEY_CLASSES_ROOT\TypeLib' -ErrorAction SilentlyContinue | ForEach-Object {
        Get-ChildItem $_.PSPath -ErrorAction SilentlyContinue | ForEach-Object {
            Get-ChildItem $_.PSPath -ErrorAction SilentlyContinue | ForEach-Object {
                foreach ($plat in 'win64', 'win32') {
                    $v = (Get-ItemProperty (Join-Path $_.PSPath $plat) -ErrorAction SilentlyContinue).'(default)'
                    if (-not $v) { continue }
                    $file = ($v -replace '\\\d+$', '').Trim('"')
                    if ($file.StartsWith($installRoot, [StringComparison]::OrdinalIgnoreCase) -and
                        [IO.Path]::GetExtension($file) -ne '.tlb' -and (Test-Path $file)) {
                        [void]$embedded.Add($file)
                    }
                }
            }
        }
    }
    Write-Host ("Typelibs embutidas: {0} ({1})" -f $embedded.Count, (($embedded | ForEach-Object { Split-Path -Leaf $_ }) -join ', '))

    New-Item -ItemType Directory -Force $inventory | Out-Null
    $dumpArgs = @('--dir', $ProgramDir, '--out', $apiJson, '--typelibs', (Join-Path $inventory 'typelibs.json'))
    foreach ($f in $embedded) { $dumpArgs += @('--file', $f) }
    & dotnet run -c Release --project (Join-Path $skill 'scripts\ApiDump') -- @dumpArgs
    if ($LASTEXITCODE -ne 0) { throw "ApiDump falhou ($LASTEXITCODE)." }
}

& $py.Source -I (Join-Path $root 'tools\build_sdk.py') --db $apiJson --out (Join-Path $root 'docs\sdk')
if ($LASTEXITCODE -ne 0) { throw "build_sdk.py falhou ($LASTEXITCODE)." }
Write-Host "Pronto: docs\sdk\README.md"
