# Memastikan aplikasi lama benar-benar bisa update dari rilis terbaru di GitHub.
$ErrorActionPreference = 'Stop'
trap { "::error::$($_.Exception.Message) baris $($_.InvocationInfo.ScriptLineNumber)"; exit 1 }
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
Add-Type 'using System;using System.Runtime.InteropServices;public class W{[DllImport("user32.dll")]public static extern IntPtr PostMessage(IntPtr h,uint m,IntPtr w,IntPtr l);}'
$A = [Windows.Automation.AutomationElement]
$repo = 'https://github.com/Gusgus1331-dayum/pdf-reducer'
$dir = Join-Path $env:RUNNER_TEMP 'lama'; mkdir $dir | Out-Null; $app = "$dir\PDF-Reducer.exe"
Invoke-WebRequest "$repo/raw/v2.1.0/PDF-Reducer.exe" -OutFile $app -UseBasicParsing
foreach ($m in 'HEAD', 'GET') {
  try { $r = Invoke-WebRequest "$repo/releases/latest/download/PDF-Reducer.exe" -Method $m -UseBasicParsing; "::notice::$m $($r.StatusCode)" } catch { "::notice::$m gagal: $($_.Exception.Message)" }
}
$p = Start-Process $app -PassThru; $e = $null; $t = Get-Date
while (-not $e -and ((Get-Date) - $t).TotalSeconds -lt 40) {
  Start-Sleep -m 200; $p.Refresh()
  if ($p.MainWindowHandle) { try { $e = $A::FromHandle($p.MainWindowHandle).FindAll('Descendants', [Windows.Automation.Condition]::TrueCondition) | ? { $_.Current.Name -like 'Update ke versi*' } | select -First 1 } catch { $e = $null } } # jendela belum siap
}
if (-not $e) { '::error::Versi 2.1.0 tidak menawarkan update. Pastikan PDF-Reducer.exe dilampirkan di rilis.'; Stop-Process $p -Force; exit 1 }
"::notice::$($e.Current.Name)"
[void][W]::PostMessage([IntPtr]$e.Current.NativeWindowHandle, 0xF5, [IntPtr]::Zero, [IntPtr]::Zero)
if (-not $p.WaitForExit(30000)) { '::error::Update tidak selesai'; Stop-Process $p -Force; exit 1 }
Start-Sleep 2
$v = (Get-Item $app).VersionInfo.ProductVersion; $q = Get-Process PDF-Reducer -ErrorAction SilentlyContinue
"::notice::Sesudah update: versi $v, terbuka lagi: $($null -ne $q)"
$q | Stop-Process -Force
if ($v -eq '2.1.0' -or -not $q) { exit 1 }
