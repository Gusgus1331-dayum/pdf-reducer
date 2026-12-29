Add-Type -AssemblyName System.Drawing,System.Windows.Forms,UIAutomationClient,UIAutomationTypes
Add-Type 'using System;using System.Runtime.InteropServices;public class W{[StructLayout(LayoutKind.Sequential)]public struct R{public int L,T,Rr,B;}[DllImport("user32.dll")]public static extern bool GetWindowRect(IntPtr h,out R r);[DllImport("user32.dll")]public static extern bool SetForegroundWindow(IntPtr h);[DllImport("user32.dll")]public static extern IntPtr PostMessage(IntPtr h,uint m,IntPtr w,IntPtr l);[DllImport("user32.dll")]public static extern bool PrintWindow(IntPtr h,IntPtr dc,uint f);}'
$A=[Windows.Automation.AutomationElement]
function Shot($p,$n){$r=New-Object W+R;[void][W]::GetWindowRect($p.MainWindowHandle,[ref]$r);$b=New-Object Drawing.Bitmap ($r.Rr-$r.L),($r.B-$r.T);$g=[Drawing.Graphics]::FromImage($b);$dc=$g.GetHdc();[void][W]::PrintWindow($p.MainWindowHandle,$dc,2);$g.ReleaseHdc($dc);$b.Save("$PWD\res\$n.png")}
function Start-App($a){$sw=[Diagnostics.Stopwatch]::StartNew();if($a){$p=Start-Process out\PDF-Reducer.exe -ArgumentList $a -PassThru}else{$p=Start-Process out\PDF-Reducer.exe -PassThru};[void]$p.WaitForInputIdle();while(!$p.MainWindowHandle){Start-Sleep -m 5;$p.Refresh()};"start $($sw.ElapsedMilliseconds)ms" | Out-Host;$p}
function Mem($p,$t){$p.Refresh();"$t ws=$([int]($p.WorkingSet64/1MB))MB private=$([int]($p.PrivateMemorySize64/1MB))MB peak=$([int]($p.PeakWorkingSet64/1MB))MB"}
function Btn($p,$name){$w=$A::FromHandle($p.MainWindowHandle);$w.FindFirst('Descendants',(New-Object Windows.Automation.PropertyCondition $A::NameProperty,$name))}
function Click($e){$h=[IntPtr]$e.Current.NativeWindowHandle;if($e.Current.ClassName -like '*BUTTON*'){[void][W]::PostMessage($h,0xF5,0,0)}else{$at=[IntPtr](($script:lx)+(8 -shl 16));[void][W]::PostMessage($h,0x200,0,$at);[void][W]::PostMessage($h,0x201,1,$at);[void][W]::PostMessage($h,0x202,0,$at)}};$script:lx=80
$p=Start-App; Start-Sleep 1; Mem $p 'idle'; Shot $p 'a-kosong'; $p.CloseMainWindow()|Out-Null; Start-Sleep 1
$d="$PWD\hasil"; mkdir $d -f|Out-Null; mkdir "$env:APPDATA\PDF Reducer" -f|Out-Null; Set-Content "$env:APPDATA\PDF Reducer\settings.txt" @('1','folder',$d)
$p=Start-App ((Get-ChildItem citest\pdf\*.pdf|%{'"'+$_.FullName+'"'}) -join ' '); Start-Sleep 1; Shot $p 'b-siap'
$b=Btn $p 'Kecilkan 4 PDF'; $sw=[Diagnostics.Stopwatch]::StartNew(); Click $b
while($sw.Elapsed.TotalSeconds -lt 40 -and -not (Btn $p 'Buka folder hasil')){Start-Sleep -m 50; $p.Refresh(); $mx=[Math]::Max([int]$mx,[int]($p.WorkingSet64/1MB))}; "max $mx MB"
"work $($sw.ElapsedMilliseconds)ms"; Start-Sleep 1; Shot $p 'c-selesai'; Mem $p 'after'
(Get-ChildItem $d -Force | % {"$($_.Name) $($_.Length)"})
$l=Btn $p 'Cara pakai'; if($l){try{Click $l}catch{"link: $_"; $k=$l.FindFirst('Descendants',[Windows.Automation.Condition]::TrueCondition); if($k){Click $k}}}; Start-Sleep 1; Shot $p 'd-panduan'
$k=Btn $p 'Kembali'; Click $k; Start-Sleep 1; $k=Btn $p 'Pilih folder'; Click $k; Start-Sleep 4
$b=New-Object Drawing.Bitmap 1024,768;$g=[Drawing.Graphics]::FromImage($b);$g.CopyFromScreen(0,0,0,0,$b.Size);$b.Save("$PWD\res\e-folder.png")
$w=$A::FromHandle($p.MainWindowHandle);$ok=$w.FindFirst('Descendants',(New-Object Windows.Automation.PropertyCondition $A::NameProperty,'Pilih folder ini')); "dialog $($null -ne $ok)"; if($ok){[void][W]::PostMessage([IntPtr]$ok.Current.NativeWindowHandle,0xF5,0,0)}; Start-Sleep 2; Shot $p 'f-setelah'; Get-Content "$env:APPDATA\PDF Reducer\settings.txt"
"alive $(!$p.HasExited)"; $p.Kill()
