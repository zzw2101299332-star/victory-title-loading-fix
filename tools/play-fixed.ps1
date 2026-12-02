# 一键启动：先起 int3 补丁器，再起兼容层，25 秒后自动打 300 ms 补丁。
# 双击同目录的 play-fixed.cmd 也可。路径按自己机器改前三行。
$ErrorActionPreference = 'SilentlyContinue'

$bin     = 'D:\_gta6_src\bin'          # wf4.exe / bp.exe 所在目录
$rt      = 'C:\Users\Administrator\AppData\Local\CoolFoxLauncher\runtimes\Foxhound-2532470C0F8EB7BBBFAE'
$g       = 'D:\gta6\GTA6.Xbox.v1.0.2.1-CYBERLEEK'
$console = 'series-s'                  # series-s 能进世界；series-x 在旧驱动下进不去

$exe  = Join-Path $rt 'victory.exe'
$game = Join-Path $g 'game_scarlett_master.exe'

foreach ($n in 'wf4','bp','victory') { Get-Process -Name $n | Stop-Process -Force }
Start-Sleep -Seconds 2

$env:VICTORY_MENU_RES  = '1440'
$env:VICTORY_MENU_DLSS = 'off'   # quality 会让层要求下载 DLSS 文件
$env:VICTORY_GAME_DIR  = $g
$env:VICTORY_KEYS      = '18:Enter,30:Enter,42:Enter,54:Enter'
$env:VICTORY_LOG       = 'info'

$logdir = Join-Path $bin 'logs'
New-Item -ItemType Directory -Force -Path $logdir | Out-Null
$wlog = Join-Path $logdir 'wf4.log'
$out  = Join-Path $logdir 'game-out.txt'
$err  = Join-Path $logdir 'game-err.txt'
Remove-Item $wlog,$out,$err -Force

Write-Host '[1/3] int3 patcher ...'
Start-Process (Join-Path $bin 'wf4.exe') -ArgumentList '--log',$wlog,'--sec','1800','0x4DCBC52' -WindowStyle Hidden
Start-Sleep -Milliseconds 900

Write-Host '[2/3] game ...'
$p = Start-Process -FilePath $exe -ArgumentList @('run',$game,'--console',$console,'--execute') `
     -WorkingDirectory $rt -PassThru -RedirectStandardOutput $out -RedirectStandardError $err

Start-Sleep -Seconds 25
$m = [regex]::Match((Get-Content $wlog | Select-String 'base=' | Select-Object -Last 1).Line, 'base=0x([0-9A-Fa-f]+)')
if (-not $m.Success) { Write-Host 'patcher did not report a base address; aborted.'; exit 1 }
$va = [Convert]::ToUInt64($m.Groups[1].Value,16) + 0x2250F1

Write-Host ('[3/3] wait-timeout patch at title+0x2250F1 (0x{0:X}) ...' -f $va)
& (Join-Path $bin 'bp.exe') $p.Id ('0x' + $va.ToString('X')) 'BA2C010000' | ForEach-Object { Write-Host ('      ' + $_) }

Write-Host ''
Write-Host 'Patches applied. Posters ~30 s, loading starts ~2 min, world frame ~20 s later.'
Write-Host 'This build still shows a black world: see README section 3.'
