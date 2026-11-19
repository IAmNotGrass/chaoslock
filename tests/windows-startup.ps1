# Read the controls exposed by the packaged app in its real Windows desktop window.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$env:WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS = '--force-renderer-accessibility'
$env:WEBVIEW2_USER_DATA_FOLDER = Join-Path $env:RUNNER_TEMP 'chaoslock-startup-webview'
$expected = @('混沌模式', '加强商店局', '异化商店局', '火力全开', '铁拳局', '植物大战僵尸', '全员 Lash', '千人一面', '巨人与小人', '隐身对决')
$app = Start-Process -FilePath .\Chaoslock-preview.exe -PassThru
$deadline = [DateTime]::UtcNow.AddSeconds(90)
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
        $missing = @($expected | Where-Object { $title = $_; !($cards | Where-Object { $_ -like "$title*" }) })
        $version = $names | Where-Object { $_ -match '程序 v\d.*插件 v\d' } | Select-Object -First 1
        if ($missing.Count -eq 0 -and $version -and [int]$players -gt 0) {
            Write-Host "Windows startup passed: $($expected -join ', '); $version; maxPlayers=$players"
            return
        }
    } while ([DateTime]::UtcNow -lt $deadline)
    throw "Incomplete desktop UI. Window='$($app.MainWindowTitle)' Missing='$($missing -join ', ')' Versions='$version' Players='$players' Controls='$($names -join ' | ')'"
} finally {
    if (!$app.HasExited) { Stop-Process -Id $app.Id -Force; $app.WaitForExit() }
}
