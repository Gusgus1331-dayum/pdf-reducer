# Menjalankan aplikasi sungguhan: mengecilkan file, lalu memperbarui diri. Hanya untuk mesin tes (mengubah hosts dan sertifikat).
param($Exe, $Baru)
$ErrorActionPreference = 'Stop'
if (-not $env:GITHUB_ACTIONS) { throw 'Skrip ini mengubah hosts dan sertifikat, jadi hanya untuk GitHub Actions.' }
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
Add-Type 'using System;using System.Runtime.InteropServices;public class W{[DllImport("user32.dll")]public static extern IntPtr PostMessage(IntPtr h,uint m,IntPtr w,IntPtr l);[DllImport("user32.dll")]public static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int cx,int cy,uint f);[DllImport("user32.dll")]public static extern bool SetCursorPos(int x,int y);[DllImport("user32.dll")]public static extern void mouse_event(uint f,uint x,uint y,uint d,UIntPtr e);}'
$A = [Windows.Automation.AutomationElement]
$script:gagal = 0
function Check($what, $ok, $info = '') { if ($ok) { "ok    $what $info" } else { "GAGAL $what $info"; "::error::$what $info"; $script:gagal++ } }
function Names($p) { $p.Refresh(); if ($p.HasExited -or -not $p.MainWindowHandle) { return @() }; @($A::FromHandle($p.MainWindowHandle).FindAll('Descendants', [Windows.Automation.Condition]::TrueCondition) | % { $_.Current.Name }) }
function Wait-Name($p, $name, $sec = 20) { $t = Get-Date; while (((Get-Date) - $t).TotalSeconds -lt $sec) { try { if ((Names $p) -like $name) { return $true } } catch {}; Start-Sleep -m 100 }; $false }
function Click($p, $name, $x) {
  $e = $A::FromHandle($p.MainWindowHandle).FindFirst('Descendants', (New-Object Windows.Automation.PropertyCondition $A::NameProperty, $name))
  while (-not $e.Current.NativeWindowHandle) { $e = [Windows.Automation.TreeWalker]::RawViewWalker.GetParent($e) }
  $t = Get-Date; while (-not $e.Current.IsEnabled -and ((Get-Date) - $t).TotalSeconds -lt 40) { Start-Sleep -m 100 }
  $ms = [int]((Get-Date) - $t).TotalMilliseconds; if ($ms -gt 200) { Write-Host "::notice::'$name' baru aktif setelah $ms ms" }
  $h = [IntPtr]$e.Current.NativeWindowHandle
  if ($x) { # link hanya menerima klik dari kursor sungguhan
    [void][W]::SetWindowPos($p.MainWindowHandle, [IntPtr]-1, 0, 0, 0, 0, 3)
    $r = $A::FromHandle($h).Current.BoundingRectangle
    [void][W]::SetCursorPos([int]$r.X + $x, [int]$r.Y + 8); Start-Sleep -m 200
    [W]::mouse_event(2, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -m 50; [W]::mouse_event(4, 0, 0, 0, [UIntPtr]::Zero)
  }
  else { [void][W]::PostMessage($h, 0xF5, [IntPtr]::Zero, [IntPtr]::Zero) }
}
function Stop-App { Get-Process PDF-Reducer -ErrorAction SilentlyContinue | % { $_.Kill(); $_.WaitForExit() } }

$dir = Join-Path $env:RUNNER_TEMP 'aplikasi'; $srv = Join-Path $env:RUNNER_TEMP 'server'; mkdir $dir, $srv | Out-Null
$app = Join-Path $dir 'PDF-Reducer.exe'; Copy-Item $Exe $app; Copy-Item tes\contoh\miring.jpg, tes\contoh\dokumen.pdf $dir

$cert = New-SelfSignedCertificate -DnsName github.com -CertStoreLocation Cert:\LocalMachine\My
$pw = ConvertTo-SecureString tes -AsPlainText -Force
Export-PfxCertificate $cert "$srv\c.pfx" -Password $pw | Out-Null
Import-PfxCertificate "$srv\c.pfx" Cert:\LocalMachine\Root -Password $pw | Out-Null
$ErrorActionPreference = 'Continue'
& 'C:\Program Files\Git\usr\bin\openssl.exe' pkcs12 -in "$srv\c.pfx" -out "$srv\cert.pem" -nodes -passin pass:tes 2>$null
$ErrorActionPreference = 'Stop'
$hosts = "$env:SystemRoot\System32\drivers\etc\hosts"; $asli = Get-Content $hosts -Raw
Add-Content $hosts "`r`n127.0.0.1 github.com"
$py = Start-Process python -ArgumentList 'tes\server.py', $srv -PassThru -NoNewWindow
try {
  Start-Sleep 2
  # 1. rilis tanpa .exe: tidak menawarkan update. Sekaligus mengecilkan foto dan PDF.
  $p = Start-Process $app -ArgumentList "`"$dir\miring.jpg`" `"$dir\dokumen.pdf`"" -PassThru
  Check 'jendela terbuka' (Wait-Name $p 'Kecilkan 2 file')
  Start-Sleep 3; $p.Refresh()
  "::notice::RAM diam $([int]($p.WorkingSet64/1MB)) MB"
  Click $p 'Kecilkan 2 file'
  Check 'selesai mengecilkan' (Wait-Name $p 'Buka folder hasil')
  Check 'hasil ada' ((Test-Path "$dir\miring-kecil.jpg") -and (Test-Path "$dir\dokumen-kecil.pdf"))
  Check 'tidak menawarkan rilis kosong' ((Names $p) -contains 'Cek versi baru')
  foreach ($i in 1..5) {
    Click $p 'Cek versi baru'
    Check "cek manual $i" (Wait-Name $p 'Ini sudah versi terbaru.' 20) ((Names $p) -join ' | ')
    Click $p 'Kosongkan daftar' 130; Start-Sleep -m 300
    Click $p 'Cara pakai' 80; Check "panduan $i" (Wait-Name $p '1. Masukkan file' 5); Click $p 'Kembali'; Start-Sleep -m 300
    if ($i -lt 5) { Stop-App; $p = Start-Process $app -ArgumentList "`"$dir\miring.jpg`"" -PassThru; [void](Wait-Name $p 'Kecilkan file') }
  }
  Stop-App

  # Target ukuran, lalu menu klik kanan sungguhan dengan beberapa file sekaligus
  $set = "$env:APPDATA\PDF Reducer\settings.txt"
  mkdir (Split-Path $set) -Force | Out-Null; Set-Content $set @('3', 'same', '', '30 KB')
  Remove-Item "$dir\*-kecil*"
  $p = Start-Process $app -PassThru
  Check 'pilihan batas terlihat' (Wait-Name $p 'Maksimal per file')
  Check 'batas isian sendiri diingat' ((Names $p) -contains '30 KB' -or ($A::FromHandle($p.MainWindowHandle).FindAll('Descendants', [Windows.Automation.Condition]::TrueCondition) | % { $v = $null; if ($_.TryGetCurrentPattern([Windows.Automation.ValuePattern]::Pattern, [ref]$v)) { $v.Current.Value } }) -contains '30 KB')
  Click $p 'Tampilkan di menu klik kanan Windows'
  Check 'menu dipasang' (Wait-Name $p 'Siap. Klik kanan*')
  Stop-App
  $folder = (New-Object -ComObject Shell.Application).NameSpace($dir)
  $verb = $folder.ParseName('miring.jpg').Verbs() | ? { $_.Name -replace '&' -eq 'Kecilkan gambar (Target 30 KB)' }
  Check 'menu muncul di Explorer' ($null -ne $verb)
  function Hasil($f, $sec) { $t = Get-Date; while (-not (Test-Path $f) -and ((Get-Date) - $t).TotalSeconds -lt $sec) { Start-Sleep -m 100 }; Test-Path $f }
  $verb.DoIt()
  $jendela = $false; $t = Get-Date
  while (-not (Test-Path "$dir\miring-kecil.jpg") -and ((Get-Date) - $t).TotalSeconds -lt 20) {
    Get-Process PDF-Reducer -ErrorAction SilentlyContinue | % { if ($_.MainWindowHandle -ne 0) { $jendela = $true } }; Start-Sleep -m 50
  }
  Check 'klik kanan langsung mengecilkan' (Test-Path "$dir\miring-kecil.jpg")
  Start-Sleep 1
  Check 'pas di bawah target' ((Get-Item "$dir\miring-kecil.jpg").Length -le 30000) (Get-Item "$dir\miring-kecil.jpg").Length
  Stop-App
  function Tutup-Sendiri { $t = Get-Date; while (Get-Process PDF-Reducer -ErrorAction SilentlyContinue) { if (((Get-Date) - $t).TotalSeconds -gt 25) { return $false }; Get-Process PDF-Reducer -ErrorAction SilentlyContinue | % { if ($_.MainWindowHandle -ne 0) { $script:jendela = $true } }; Start-Sleep -m 100 }; $true }
  Set-Content "$dir\rusak.pdf" 'bukan pdf'
  Start-Process $app -ArgumentList '--kecilkan', "`"$dir\rusak.pdf`""; Start-Sleep 1
  Check 'file rusak: menutup sendiri' (Tutup-Sendiri)
  foreach ($i in 1..8) { Copy-Item tes\contoh\dokumen.pdf "$dir\berkas $i.pdf" }
  foreach ($i in 1..8) { Start-Process $app -ArgumentList '--kecilkan', "`"$dir\berkas $i.pdf`"" }
  $t = Get-Date; while (@(Get-ChildItem "$dir\berkas *-kecil.pdf").Count -lt 8 -and ((Get-Date) - $t).TotalSeconds -lt 30) { Start-Sleep -m 100 }
  Check 'delapan file sekaligus' (@(Get-ChildItem "$dir\berkas *-kecil.pdf").Count -eq 8) @(Get-ChildItem "$dir\berkas *-kecil.pdf").Count
  Start-Sleep 2
  Check 'cukup satu proses' (@(Get-Process PDF-Reducer).Count -eq 1) @(Get-Process PDF-Reducer).Count
  Check 'selesai lalu menutup sendiri' (Tutup-Sendiri)
  Check 'tidak pernah membuka jendela' (-not $jendela)
  $p = Start-Process $app -PassThru; [void](Wait-Name $p 'Pilih file')
  Click $p 'Tampilkan di menu klik kanan Windows'
  Check 'menu dihapus' ((Wait-Name $p 'Menu klik kanan dihapus.') -and -not (Test-Path 'HKCU:\Software\Classes\SystemFileAssociations\.pdf\shell\PDFReducer'))
  Stop-App

  # 2. isi rilis salah: aplikasi lama harus tetap utuh
  Copy-Item $Exe "$srv\rilis.exe"; $hash = (Get-FileHash $app).Hash
  $p = Start-Process $app -PassThru
  Check 'tulisan update muncul' (Wait-Name $p 'Update ke versi 9.9.9')
  Click $p 'Update ke versi 9.9.9'
  Check 'rilis salah ditolak' (Wait-Name $p 'File versi baru di GitHub belum benar*')
  Check 'aplikasi lama utuh' ((Get-FileHash $app).Hash -eq $hash -and -not (Test-Path "$app.baru"))
  Stop-App

  # 3. update sungguhan
  Copy-Item $Baru "$srv\rilis.exe" -Force
  $p = Start-Process $app -PassThru
  [void](Wait-Name $p 'Update ke versi 9.9.9')
  Click $p 'Update ke versi 9.9.9'
  Check 'versi lama menutup' ($p.WaitForExit(20000))
  $q = Get-Process PDF-Reducer -ErrorAction SilentlyContinue | select -First 1
  Check 'versi baru terbuka' ($q -and (Wait-Name $q 'Aplikasi sudah diperbarui ke versi 9.9.9.'))
  Check 'file sudah baru' ((Get-FileHash $app).Hash -eq (Get-FileHash $Baru).Hash)
  Start-Sleep 2
  Check 'file lama dibersihkan' (-not (Test-Path "$app.lama") -and -not (Test-Path "$app.baru"))
}
catch { "::error::$($_.Exception.Message) baris $($_.InvocationInfo.ScriptLineNumber)"; $script:gagal++ }
finally { Stop-App; $py.Kill(); [IO.File]::WriteAllText($hosts, $asli) }
exit $script:gagal
