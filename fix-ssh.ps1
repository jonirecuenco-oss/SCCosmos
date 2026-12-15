$ErrorActionPreference = 'Continue'
$esAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $esAdmin) {
    Write-Host 'Pidiendo permisos de administrador...'
    Start-Process powershell -Verb RunAs -ArgumentList @('-NoProfile','-ExecutionPolicy','Bypass','-NoExit','-File',('"' + $PSCommandPath + '"'))
    return
}

$log = 'C:\Users\jrecuenco\fix-ssh.log'
"=== $(Get-Date -Format o) ===" | Out-File -FilePath $log -Encoding utf8
function Say($m) { $m | Tee-Object -FilePath $log -Append | Out-Host }

Say '--- SERVICIO sshd ---'
$svc = Get-Service sshd -ErrorAction SilentlyContinue
if ($svc) { Say ("estado: " + $svc.Status + " | inicio: " + $svc.StartType) } else { Say 'NO EXISTE el servicio sshd' }

Say ''
Say '--- PERFILES DE RED ---'
Get-NetConnectionProfile | ForEach-Object { Say ("  " + $_.Name + " | " + $_.InterfaceAlias + " | " + $_.NetworkCategory) }

Say ''
Say '--- REGLAS SSH EN EL FIREWALL ---'
$reglas = Get-NetFirewallRule -ErrorAction SilentlyContinue | Where-Object { $_.DisplayName -match 'ssh|OpenSSH' }
if ($reglas) {
    foreach ($r in $reglas) { Say ("  " + $r.DisplayName + " | enabled=" + $r.Enabled + " | " + $r.Direction + " | " + $r.Action + " | perfil=" + $r.Profile) }
} else { Say '  ninguna' }

Say ''
Say '--- ESCUCHANDO EN 22 ---'
$l = Get-NetTCPConnection -State Listen -LocalPort 22 -ErrorAction SilentlyContinue
if ($l) { foreach ($c in $l) { Say ("  " + $c.LocalAddress + ":" + $c.LocalPort + " pid=" + $c.OwningProcess) } } else { Say '  NADA escucha en el puerto 22' }

Say ''
Say '--- ARREGLOS ---'
Set-Service -Name sshd -StartupType Automatic -ErrorAction SilentlyContinue
Say ('inicio automatico: ' + (Get-Service sshd).StartType)
try { Start-Service sshd -ErrorAction Stop; Say 'servicio arrancado' } catch { Say ('no se pudo arrancar: ' + $_.Exception.Message) }
Start-Sleep -Seconds 2
Say ('estado ahora: ' + (Get-Service sshd).Status)

foreach ($n in @('OpenSSH-Server-In-TCP-Hermes','OpenSSH-Server-In-TCP-Hermes-Restore')) {
    Get-NetFirewallRule -DisplayName $n -ErrorAction SilentlyContinue | Remove-NetFirewallRule -ErrorAction SilentlyContinue
}
$r1 = New-NetFirewallRule -DisplayName 'OpenSSH-Server-In-TCP-Hermes' -Direction Inbound -Protocol TCP -LocalPort 22 -Action Allow -Profile Any -Enabled True -ErrorAction SilentlyContinue
if ($r1) { Say 'regla TCP 22 creada (todos los perfiles)' } else { Say 'NO se pudo crear la regla TCP 22' }

Say ''
Say '--- COMPROBACION FINAL ---'
$f = Get-NetTCPConnection -State Listen -LocalPort 22 -ErrorAction SilentlyContinue
if ($f) { Say 'OK: el 22 escucha' } else { Say 'SIGUE SIN ESCUCHAR: revisar el servicio' }
Say ('perfil de red actual: ' + ((Get-NetConnectionProfile | Select-Object -First 1).NetworkCategory))
Say ''
Say 'Log guardado en C:\Users\jrecuenco\fix-ssh.log'
