# Runs Getmonitored from its source. With -Build, makes Getmonitored.exe instead. With -Test, checks the logic.
param([switch]$Build, [switch]$Test, [switch]$Tray, [string]$Data)
$ErrorActionPreference = 'Stop'

$source = 'Monitors.cs', 'App.cs', 'Look.cs', 'Windows.cs' | ForEach-Object { Join-Path $PSScriptRoot $_ }
$parts = 'PresentationFramework', 'PresentationCore', 'WindowsBase', 'System.Xaml', 'UIAutomationTypes', 'UIAutomationProvider',
    'System.Windows.Forms', 'System.Drawing', 'System.Management', 'System.Web.Extensions', 'System.Core'

if ($Build) {
    $framework = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
    $exe = Join-Path $PSScriptRoot 'Getmonitored.exe'
    $icon = Join-Path $PSScriptRoot 'Getmonitored.ico'
    Add-Type -Path $source -ReferencedAssemblies $parts
    [Getmonitored.Art]::SaveIcon($icon)
    & "$framework\csc.exe" /nologo /target:winexe /optimize+ "/out:$exe" "/win32icon:$icon" "/lib:$framework\WPF" ($parts | ForEach-Object { "/r:$_.dll" }) $source
    if ($LASTEXITCODE) { throw 'The build failed.' }
    Get-Item $exe
    return
}

Add-Type -Path $source -ReferencedAssemblies $parts

if ($Test) {
    function Assert($what, $got, $want) { if ("$got" -ne "$want") { throw "$what`: got '$got', expected '$want'" }; "ok  $what" }
    $caps = [Getmonitored.Display]::ParseCapabilities('(prot(monitor)cmds(01 02)vcp(02 10 14(05 08 0B) 60(0F 11 ) DF)mccs_ver(2.2))')
    Assert 'reads the codes a monitor lists' (($caps.Keys | ForEach-Object { '{0:X2}' -f $_ }) -join ' ') '02 10 14 60 DF'
    Assert 'reads the values of a code' ($caps[[byte]0x14] -join ' ') '5 8 11'
    Assert 'reads a list without spaces' ([Getmonitored.Display]::ParseCapabilities('vcp(021014(0508)60)').Count) 4
    Assert 'survives a cut-off list' ([Getmonitored.Display]::ParseCapabilities('(vcp(10 12 14(05').Count) 3
    Assert 'survives no list' ([Getmonitored.Display]::ParseCapabilities($null).Count) 0
    Assert 'matches a laptop panel by id' ([Getmonitored.Panel]::SameDevice('DISPLAY\AUO60ED\4&23&0&UID26_0', '\\?\DISPLAY#AUO60ED#4&23&0&UID26#{e6f0}')) $true
    Assert 'does not match a longer id' ([Getmonitored.Panel]::SameDevice('DISPLAY\AUO60ED\4&23&0&UID265_0', '\\?\DISPLAY#AUO60ED#4&23&0&UID26#{e6f0}')) $false
    Assert 'scales into a range' ([Getmonitored.Feature]::ToRaw(50, 20, 80, 100)) 50
    Assert 'scales to a monitor that counts to 255' ([Getmonitored.Feature]::ToRaw(100, 0, 80, 255)) 204
    Assert 'every level survives a full range' ((0..100 | Where-Object { [Getmonitored.Feature]::ToLevel([Getmonitored.Feature]::ToRaw($_, 0, 100, 100), 0, 100, 100) -ne $_ }).Count) 0

    # A pretend display: changes stay in memory because the thread that talks to real ones is not started.
    $settings = New-Object Getmonitored.Settings
    $display = New-Object Getmonitored.Display -Property @{ Id = 'test'; Name = 'Test' }
    $light = New-Object Getmonitored.Feature -Property @{ Display = $display; Code = 0x10; Max = 100; RawMax = 100; Value = 70 }
    $display.Features.Add($light)
    [Getmonitored.Hub]::Displays.Add($display)
    $tick = { param($time, $idle, $video) [Getmonitored.Automatic]::Tick($settings, [datetime]$time, $idle, $video); $light.Value }
    Assert 'does nothing when switched off' (& $tick '2026-01-01 09:00' 9999 $false) 70
    $settings.ScheduleOn = $true
    Assert 'morning level' (& $tick '2026-01-01 09:00' 0 $false) 80
    $light.Value = 55
    Assert 'leaves a change by hand alone' (& $tick '2026-01-01 19:59' 0 $false) 55
    Assert 'evening level' (& $tick '2026-01-01 20:00' 0 $false) 30
    $light.Value = 44
    Assert 'nothing new at midnight' (& $tick '2026-01-02 00:01' 0 $false) 44
    Assert 'morning level again the next day' (& $tick '2026-01-02 08:00' 0 $false) 80
    $settings.IdleOn = $true
    Assert 'not away yet' (& $tick '2026-01-02 09:00' 599 $false) 80
    Assert 'a video keeps the screen bright' (& $tick '2026-01-02 09:00' 600 $true) 80
    Assert 'dims when away' (& $tick '2026-01-02 09:00' 600 $false) 10
    Assert 'a time that passes while away waits' (& $tick '2026-01-02 20:00' 700 $false) 10
    Assert 'and applies on return' (& $tick '2026-01-02 20:01' 0 $false) 30

    $power = New-Object Getmonitored.Feature -Property @{ Display = $display; Code = 0xD6; Value = 4 }
    $display.Features.Add($power)
    [void](& $tick '2026-01-02 21:00' 0 $false)
    Assert 'the click that turned it off does not turn it on' $display.IsOff $true
    [void](& $tick '2026-01-02 21:00' 300 $false)
    Assert 'stays off while nobody is there' $display.IsOff $true
    [void](& $tick '2026-01-02 21:00' 1 $false)
    Assert 'a touch turns the last screen on' $display.IsOff $false
    $second = New-Object Getmonitored.Display -Property @{ Id = 'second'; Name = 'Second' }
    [Getmonitored.Hub]::Displays.Add($second); $power.Value = 4
    [void](& $tick '2026-01-02 21:00' 1 $false)
    Assert 'one screen can stay off while another is on' $display.IsOff $true

    $folder = Join-Path ([IO.Path]::GetTempPath()) "getmonitored-test-$PID"
    $saved = [Getmonitored.Settings]::Load($folder)
    $saved.Linked = $true; $saved.Shortcuts[0].Amount = 25; $saved.Save(); $saved.Save()
    $again = [Getmonitored.Settings]::Load($folder)
    Assert 'keeps settings' "$($again.Linked) $($again.Shortcuts[0].Amount) $($again.Shortcuts[0].KeyText) $($again.Shortcuts.Count)" 'True 25 Ctrl + Alt + Page Up 2'
    Set-Content (Join-Path $folder 'settings.json') '{ not json'
    Assert 'starts fresh from a damaged file' ([Getmonitored.Settings]::Load($folder).Linked) $false
    Assert 'and keeps the damaged file' (Test-Path (Join-Path $folder 'settings.json.broken')) $true
    Remove-Item $folder -Recurse
    return
}

$options = @('--start-command', "conhost.exe powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -WindowStyle Hidden -File `"$PSCommandPath`" -Tray")
if ($Tray) { $options += '--tray' }
if ($Data) { $options += '--data', $Data }
[Getmonitored.App]::Main($options)
