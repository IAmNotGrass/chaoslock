# Read the controls exposed by the packaged app in its real Windows desktop window.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$env:WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS = '--force-renderer-accessibility'
$env:WEBVIEW2_USER_DATA_FOLDER = Join-Path $env:RUNNER_TEMP 'chaoslock-startup-webview'
# Exercise the normal preflight with real server components and a small game tree.
$base = Join-Path $env:RUNNER_TEMP ('chaoslock-preflight-' + [guid]::NewGuid())
$game = Join-Path $base 'Deadlock'
$env:CHAOSLOCK_DATA = Join-Path $base 'host'
$server = Join-Path $env:CHAOSLOCK_DATA 'server'
$replays = Join-Path $base 'player-replays'
@("$game/game/citadel", "$game/game/bin/win64", "$server/game/citadel/replays", $replays) |
    ForEach-Object { [void][IO.Directory]::CreateDirectory($_) }
[IO.File]::WriteAllText("$game/game/citadel/gameinfo.gi", '"GameInfo" {}')
[IO.File]::WriteAllText("$game/game/citadel/sync-probe.txt", 'game asset')
[IO.File]::WriteAllText("$replays/client.dem", 'client replay')
[IO.File]::WriteAllText("$server/game/citadel/replays/server.dem", 'server replay')
[void](New-Item -ItemType Junction -Path "$game/game/citadel/replays" -Target $replays)
$settings = @{ deadlockDir = $game; updateUrl = '' } | ConvertTo-Json
[IO.File]::WriteAllText("$env:CHAOSLOCK_DATA/settings.json", $settings)
$expected = @('新建玩法', '玩法', '开服')
$app = Start-Process -FilePath .\Chaoslock.exe -PassThru
$deadline = [DateTime]::UtcNow.AddSeconds(200)
try {
    do {
        Start-Sleep -Milliseconds 500
        $app.Refresh()
        if ($app.HasExited) { throw "Desktop app exited with code $($app.ExitCode)" }
        if ($app.MainWindowHandle -eq [IntPtr]::Zero) { continue }
        $window = [Windows.Automation.AutomationElement]::FromHandle($app.MainWindowHandle)
        $controls = $window.FindAll([Windows.Automation.TreeScope]::Descendants, [Windows.Automation.Condition]::TrueCondition)
        $names = @()
        $cards = @()
        $players = $null
        foreach ($control in $controls) {
            $element = $control.Current
            $names += $element.Name
            if ($element.ControlType -eq [Windows.Automation.ControlType]::Button) { $cards += $element.Name }
            if ($element.AutomationId -eq 'roomPlayers') {
                $pattern = $null
                if ($control.TryGetCurrentPattern([Windows.Automation.ValuePattern]::Pattern, [ref]$pattern)) {
                    $players = $pattern.Current.Value
                }
            }
        }
        $missing = @($expected | Where-Object { $title = $_; !($cards | Where-Object { if ($title -eq '玩法') { $_ -eq $title } else { $_ -like "$title*" } }) })
        $version = $names | Where-Object { $_ -match '^v\d+\.\d+\.\d+$' } | Select-Object -First 1  # the sidebar's one version number
        $prepared = Test-Path "$server/game/bin/win64/configs/Chaoslock/Chaoslock.jsonc"
        if ($missing.Count -eq 0 -and $version -and [int]$players -gt 0 -and $prepared) {
            if ([IO.File]::ReadAllText("$server/game/citadel/sync-probe.txt") -ne 'game asset' -or
                [IO.File]::ReadAllText("$server/game/citadel/replays/server.dem") -ne 'server replay' -or
                (Test-Path "$server/game/citadel/replays/client.dem") -or
                !(Test-Path "$server/game/bin/win64/deadworks.exe")) { throw 'Incorrect server mirror after preflight' }
            if ($names -contains '内置玩法' -or $names -contains '编辑玩法' -or $cards -like '全员 Lash*') {
                throw 'Unexpected preset or edit controls in an empty library'
            }
            Write-Host 'Packaged Windows preflight passed with a replay junction and existing server recording.'
            Write-Host "Windows startup passed: $($expected -join ', '); $version; maxPlayers=$players"
            return
        }
    } while ([DateTime]::UtcNow -lt $deadline)
    throw "Incomplete desktop UI. Prepared=$prepared Window='$($app.MainWindowTitle)' Missing='$($missing -join ', ')' Versions='$version' Players='$players' Controls='$($names -join ' | ')'"
} finally {
    if (!$app.HasExited) { Stop-Process -Id $app.Id -Force; $app.WaitForExit() }
}
