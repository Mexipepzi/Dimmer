# Test: nutzt die ScreenMoon.ps1 aus der ZIP unverändert, nur ohne den Programmstart. Ändert nichts am installierten ScreenMoon.
param([string]$Liste)
$ErrorActionPreference='Stop'
$here=$PSScriptRoot; $x=Join-Path $here 'entpackt'; $out=Join-Path $here 'bilder'
if(Test-Path $x){Remove-Item $x -Recurse -Force}
New-Item -ItemType Directory -Force $out | Out-Null
Expand-Archive (Join-Path $here 'ScreenMoon-Setup.zip') $x
$src=[IO.File]::ReadAllText("$x\ScreenMoon\Dateien\ScreenMoon.ps1")
$errs=$null;[void][Management.Automation.Language.Parser]::ParseInput($src,[ref]$null,[ref]$errs);"Parserfehler: $($errs.Count)"
$run='[ScreenMoon.Program]::Run($PSScriptRoot, $autostart)'
if(-not $src.Contains($run)){throw 'Startzeile fehlt'}
$body=$src.Replace($run,'').Replace('$PSCommandPath',"'x'") -replace '(?s)\r?\ncatch \{.*$',"`r`ncatch { throw }"
. ([scriptblock]::Create($body)); "Add-Type OK, PS $($PSVersionTable.PSVersion)"
$asm=[ScreenMoon.Program].Assembly; $f=[Reflection.BindingFlags]'Static,Instance,Public,NonPublic'
function Still($w){if($w.GetType().Name -eq 'SettingsForm'){(T 'SettingsForm').GetField('Quiet',$f).SetValue($w,$true)};$w}      # Einstellungen ohne Frage nach Ungespeichertem schließen
function T($n){$asm.GetType("ScreenMoon.$n")}
$tmp=Join-Path $here 'daten'; New-Item -ItemType Directory -Force $tmp|Out-Null
(T 'Program').GetField('BaseDir',$f).SetValue($null,$tmp)
[void](T 'Lang').GetMethod('Set',$f).Invoke($null,@('de'))
"Skalierung: $((T 'Theme').GetField('Scale',$f).GetValue($null)), Schrift: $((T 'Theme').GetField('Art',$f).GetValue($null).Name), Arbeitsbereich: $([Windows.Forms.Screen]::PrimaryScreen.WorkingArea)"
Add-Type -TypeDefinition 'using System;using System.Diagnostics;public static class Uhr{public static double Jetzt;public static Func<Stopwatch,double> F=w=>Jetzt;}'
$real=(T 'TermIntro').GetField('Clock',$f).GetValue($null)
function Shot($c,$name){$b=New-Object Drawing.Bitmap $c.Width,$c.Height;$c.DrawToBitmap($b,(New-Object Drawing.Rectangle 0,0,$c.Width,$c.Height));$b.Save("$out\$name.png");$b}
foreach($case in 'set','compact','lang'){
  (T 'TermForm').GetField('introDay',$f).SetValue($null,[DateTime]::MinValue)
  (T 'SettingsForm').GetField('ForceCompact',$f).SetValue($null,($case -eq 'compact'))
  (T 'TermIntro').GetField('Clock',$f).SetValue($null,[Uhr]::F);[Uhr]::Jetzt=0
  if($case -eq 'lang'){$form=[Activator]::CreateInstance((T 'LanguageForm'),[object[]]@('de',$null))}
  else{$form=[Activator]::CreateInstance((T 'SettingsForm'),[object[]]@([Activator]::CreateInstance((T 'Settings')),$null))}
  (T 'TermForm').GetField('WithIntro',$f).SetValue($form,$true)
  $form.Show();[Windows.Forms.Application]::DoEvents()
  $i=$form.Controls[0]; if($i.GetType().Name -ne 'TermIntro'){throw "$case : keine Animation"}
  foreach($t in 0.7,2.4,3.2,3.9,5.5,5.9499,5.951,6.4,6.8499){[Uhr]::Jetzt=$t;(Shot $i "$case-$t").Dispose()}
  $sw=[Diagnostics.Stopwatch]::StartNew();$n=0;$max=0
  for($t=0.2;$t -lt 6.8;$t+=0.05){[Uhr]::Jetzt=$t;$a=$sw.Elapsed.TotalMilliseconds;$i.Refresh();$d=$sw.Elapsed.TotalMilliseconds-$a;if($d -gt $max){$max=$d};$n++}
  "$case : Bild im Schnitt $([math]::Round($sw.Elapsed.TotalMilliseconds/$n,1)) ms, längstes $([math]::Round($max,1)) ms, Größe $($i.Size)"
  [Uhr]::Jetzt=99;for($k=0;$k -lt 20;$k++){Start-Sleep -Milliseconds 20;[Windows.Forms.Application]::DoEvents()}
  "$case : Animation weg: $($form.Controls[0].GetType().Name -ne 'TermIntro'), Fokus: $($form.ActiveControl.GetType().Name)"
  (Shot $form "$case-fertig").Dispose()
  if($case -eq 'set'){
    $wf=(T 'SettingsForm').GetField('wave',$f);$tabs=(T 'SettingsForm').GetField('tabs',$f).GetValue($form);$wreal=(T 'TermWave').GetField('Clock',$f).GetValue($null)
    (T 'TermWave').GetField('Clock',$f).SetValue($null,[Uhr]::F)
    $q=[Diagnostics.Stopwatch]::StartNew();while((T 'SettingsForm').GetField('prepared',$f).GetValue($form) -lt 8 -and $q.Elapsed.TotalSeconds -lt 10){Start-Sleep -Milliseconds 5;[Windows.Forms.Application]::DoEvents()};"Reiter vorab angelegt nach $([math]::Round($q.Elapsed.TotalMilliseconds)) ms"
    foreach($p in 1,2,3,4,5,6,7,0){[Uhr]::Jetzt=0;$q=[Diagnostics.Stopwatch]::StartNew();$tabs.Selected=$p;$ms=$q.Elapsed.TotalMilliseconds;$w=$wf.GetValue($form)
      $n=0;$q.Restart();for($t=0.02;$t -lt 0.38;$t+=0.03){[Uhr]::Jetzt=$t;$w.Refresh();$n++};$fr=$q.Elapsed.TotalMilliseconds/$n
      foreach($t in 0.1,0.18,0.26,0.379){[Uhr]::Jetzt=$t;(Shot $w "welle$p-$t").Dispose()}
      [Uhr]::Jetzt=9;for($k=0;$k -lt 6;$k++){Start-Sleep -Milliseconds 20;[Windows.Forms.Application]::DoEvents()}
      (Shot ((T 'SettingsForm').GetField('pages',$f).GetValue($form)[$p]) "welle$p-fertig").Dispose()
      "Reiter $p : Vorbereitung $([math]::Round($ms,1)) ms, Bild $([math]::Round($fr,1)) ms, Welle weg: $($null -eq $wf.GetValue($form))"}
    (T 'TermWave').GetField('Clock',$f).SetValue($null,$wreal)
    $q=[Diagnostics.Stopwatch]::StartNew();foreach($p in 1..16){$tabs.Selected=$tabs.Selected+1;[Windows.Forms.Application]::DoEvents();Start-Sleep -Milliseconds 30};while($wf.GetValue($form)){[Windows.Forms.Application]::DoEvents()}
    "16 schnelle Wechsel samt letzter Welle: $([math]::Round($q.Elapsed.TotalMilliseconds)) ms, Reiter $($tabs.Selected)"
    Add-Type -TypeDefinition 'using System;public static class Schalter{public static bool An;public static Func<bool> F=()=>An=!An;}'
    (T 'SettingsForm').GetField('DimToggle',$f).SetValue($form,[Schalter]::F);$logo=(T 'SettingsForm').GetField('logo',$f).GetValue($form)
    foreach($k in 1,2){[void][Windows.Forms.Control].GetMethod('OnClick',$f).Invoke($logo,@([EventArgs]::Empty));"Logo geklickt: gedimmt=$($logo.Dimmed)";(Shot $form "logo-klick$k").Dispose()}
  }
  (Still $form).Close();$form.Dispose()
  # zweites Öffnen am selben Tag: keine Animation
  if($case -eq 'set'){$g=[Activator]::CreateInstance((T 'SettingsForm'),[object[]]@([Activator]::CreateInstance((T 'Settings')),$null));(T 'TermForm').GetField('WithIntro',$f).SetValue($g,$true);$g.Show();[Windows.Forms.Application]::DoEvents();"zweites Öffnen ohne Animation: $($g.Controls[0].GetType().Name -ne 'TermIntro')";(Still $g).Close();$g.Dispose()}
}
# einmal in Echtzeit, dann per Taste überspringen
(T 'TermIntro').GetField('Clock',$f).SetValue($null,$real)
(T 'SettingsForm').GetField('ForceCompact',$f).SetValue($null,$false)
foreach($skip in $false,$true){
  (T 'TermForm').GetField('introDay',$f).SetValue($null,[DateTime]::MinValue)
  $form=[Activator]::CreateInstance((T 'SettingsForm'),[object[]]@([Activator]::CreateInstance((T 'Settings')),$null))
  (T 'TermForm').GetField('WithIntro',$f).SetValue($form,$true)
  $sw=[Diagnostics.Stopwatch]::StartNew();$form.Show()
  while($form.Controls[0].GetType().Name -eq 'TermIntro' -and $sw.Elapsed.TotalSeconds -lt 12){[Windows.Forms.Application]::DoEvents();Start-Sleep -Milliseconds 2
    if($skip -and $sw.Elapsed.TotalSeconds -gt 1){(T 'TermIntro').GetMethod('Skip',$f).Invoke($form.Controls[0],@());$skip=$false}}
  "Echtzeit bis zum Ende: $([math]::Round($sw.Elapsed.TotalSeconds,2)) s"
  (Still $form).Close();$form.Dispose()
}
Add-Type -Namespace W -Name U -MemberDefinition '[DllImport("user32.dll")]public static extern bool SystemParametersInfo(uint a,uint b,ref bool c,uint d);'
$an=$false;[void][W.U]::SystemParametersInfo(0x1042,0,[ref]$an,0);"Windows-Animationseffekte an: $an"
$dev=(T 'Resolutions').GetField('Devices',$f).GetValue($null).Invoke()
foreach($d in $dev){"$d : jetzt $((T 'Resolutions').GetField('Current',$f).GetValue($null).Invoke($d).Label)";"   angeboten: "+(@((T 'Resolutions').GetField('List',$f).GetValue($null).Invoke($d) | ForEach-Object {$_.Label}) -join ' | ')}
foreach($m in 1,2){
  $set=[Activator]::CreateInstance((T 'Settings'));(T 'Settings').GetField('Motion',$f).SetValue($set,$m);(T 'TermForm').GetField('introDay',$f).SetValue($null,[DateTime]::MinValue)
  $form=[Activator]::CreateInstance((T 'SettingsForm'),[object[]]@($set,$null));(T 'TermForm').GetField('WithIntro',$f).SetValue($form,$true);$form.Show();[Windows.Forms.Application]::DoEvents()
  $intro=$form.Controls[0].GetType().Name -eq 'TermIntro';$sw=[Diagnostics.Stopwatch]::StartNew();(T 'SettingsForm').GetField('tabs',$f).GetValue($form).Selected=2;$w=(T 'SettingsForm').GetField('wave',$f).GetValue($form)
  if($w){Start-Sleep -Milliseconds 90;$w.Refresh();(Shot $w "leichte-welle").Dispose()};while((T 'SettingsForm').GetField('wave',$f).GetValue($form)){[Windows.Forms.Application]::DoEvents()}
  "Animationen $m : Startanimation $intro, Welle $($null -ne $w), fertig nach $([math]::Round($sw.Elapsed.TotalMilliseconds)) ms";(Still $form).Close();$form.Dispose()
}
(T 'Theme').GetField('Motion',$f).SetValue($null,0)
$lc=(T 'Local').GetField('Culture',$f);$was=$lc.GetValue($null);"Uhrzeit wie in Windows: $((T 'Local').GetMethod('Time',$f).Invoke($null,@([DateTime]'2026-12-22 18:30',$was.Invoke()))) ($($was.Invoke().Name))"
Add-Type -TypeDefinition 'using System;using System.Globalization;public static class Region{public static string N;public static Func<CultureInfo> F=()=>new CultureInfo(N,false);}'
$lc.SetValue($null,[Region]::F)
foreach($r in 'en-US','de-DE','en-GB'){[Region]::N=$r;$form=[Activator]::CreateInstance((T 'SettingsForm'),[object[]]@([Activator]::CreateInstance((T 'Settings')),$null));$form.Show();(T 'SettingsForm').GetField('tabs',$f).GetValue($form).Selected=3
  for($k=0;$k -lt 40;$k++){Start-Sleep -Milliseconds 20;[Windows.Forms.Application]::DoEvents()};(Shot $form "uhrzeit-$r").Dispose();(Still $form).Close();$form.Dispose();"$r : $((T 'Local').GetMethod('Time',$f).Invoke($null,@([DateTime]'2026-12-22 18:30',[Region]::F.Invoke())))"}
$lc.SetValue($null,$was)
# Reiter in allen Sprachen und die Rückfrage, beides nur anzeigen. Die Auflösung wird nirgends umgestellt.
$d=@($dev)[0];$modes=(T 'Resolutions').GetField('List',$f).GetValue($null).Invoke($d);$now=(T 'Resolutions').GetField('Current',$f).GetValue($null).Invoke($d)
$code='SM1;1280x960;Mein%20%2AZiel%2A%5Fx%3B%20%C3%BC%20%F0%9F%8E%AF;;4BDC'
$read=(T 'PresetCode').GetMethod('Read',$f);$write=(T 'PresetCode').GetMethod('Write',$f)
$p=$read.Invoke($null,@($code,$null));"Code gelesen: $($p.Name), wieder gleich: $($write.Invoke($null,@($p)) -ceq $code), verändert abgelehnt: $($null -eq $read.Invoke($null,@($code.Replace('1280','1281'),$null)))"
$own=(T 'Settings').GetField('Presets',$f).GetValue([Activator]::CreateInstance((T 'Settings')));[void]$own.Add($p)
# Geräte-Manager: nur lesen. Der Helfer läuft ohne Adminrechte mit einer Id, die es nicht gibt, muss also mit 1 enden und ändert nichts.
$sd=T 'ScreenDevices';$paths=$sd.GetField('Paths',$f).GetValue($null).Invoke()
foreach($x in $sd.GetField('List',$f).GetValue($null).Invoke()){"Bildschirm: $($x.Id) aktiv=$($x.On)"}
foreach($x in $paths){"Ausgang: $($x.Key) UID$($x.Value[0]) Art $($x.Value[1]), Id: $((T 'Hardware').GetField('IdOf',$f).GetValue($null).Invoke($x.Key))"}
$ids=[Collections.Generic.List[string]]::new();$ids.Add('DISPLAY\SMTEST0\0&0&0&UID0')
$cmd=$sd.GetMethod('Script',$f).Invoke($null,@($ids,$false,"$tmp\O'Neil.txt"))
$h=Start-Process powershell.exe -ArgumentList ('-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command "'+$cmd+'"') -WindowStyle Hidden -PassThru -Wait -RedirectStandardError "$tmp\helfer.txt";"Helfer: Exit $($h.ExitCode), Fehler: '$(Get-Content "$tmp\helfer.txt" -Raw)'"
"Formular: $((T 'Feedback').GetMethod('Page',$f).Invoke($null,@('bug.yml',$true)))"
# Community-Liste: einmal echt von GitHub laden (-Liste = Adresse), ohne Adresse nur der Fehlerfall
$c=T 'Community';if($Liste){$c.GetField('Address',$f).SetValue($null,$Liste)}
[void]$c.GetMethod('Refresh',$f).Invoke($null,@());$q=[Diagnostics.Stopwatch]::StartNew();do{Start-Sleep -Milliseconds 50}while($c.GetField('loading',$f).GetValue($null) -and $q.Elapsed.TotalSeconds -lt 20)
"Community: $($c.GetProperty('Items',$f).GetValue($null,$null).Count) Presets, gespeichert: $(Test-Path "$tmp\ScreenMoon.presets"), $([math]::Round($q.Elapsed.TotalMilliseconds)) ms"
# Bildschirm schwarz: hier nur lesen und zeichnen, nichts wird schwarz oder verstellt
foreach($d in (T 'Hardware').GetMethod('DetectReal',$f).Invoke($null,@())){$dt=$d.GetType();$dials=$dt.GetField('Dials',$f).GetValue($d)
  "Hintergrundlicht: DDC-Regler $($dials.Count), Werte: $(($dials|%{$_.GetType().GetField('Get',$f).GetValue($_).Invoke()}) -join ' '), eingebaut: $($dt.GetField('Internal',$f).GetValue($d))"}
"Laptop-Helligkeit: $((T 'Brightness').GetMethod('Get',$f).Invoke($null,@()))"
$aw=(T 'BlackScreen').GetField('KeepAwake',$f).GetValue($null);$aw.Invoke($true);$aw.Invoke($false);'Wachhalten: ein und aus ok'
$hk=[Activator]::CreateInstance((T 'HotkeyWindow'));$keys=[Activator]::CreateInstance((T 'Settings')).Keys
foreach($i in 5,6){"Taste $((T 'HotkeyWindow').GetMethod('Describe',$f,$null,[type[]]@((T 'Hotkey')),$null).Invoke($null,@($keys[$i]))) frei: $($hk.Register($i,$keys[$i]))"};$hk.UnregisterAll()
$bf=[Activator]::CreateInstance((T 'BlackForm'),[object[]]@([Drawing.Rectangle]::new(100,100,600,160),$null))
(T 'BlackForm').GetField('hint',$f).SetValue($bf,[string[]]@('DER PC ARBEITET WEITER.','ZURÜCK: ALTGR + F5, ESC ODER KLICK'))
$bi=New-Object Drawing.Bitmap 600,160;$bf.DrawToBitmap($bi,[Drawing.Rectangle]::new(0,0,600,160));$bi.Save("$PSScriptRoot\bilder\schwarz.png");$bi.Dispose();$bf.Dispose()
# Ungespeicherte Änderungen: echte Fenster, die Antwort gibt ein Zeitgeber
$SFTyp=T 'SettingsForm'
foreach($case in @('nichts','Cancel',0),@('zurück','Cancel',1),@('verwerfen','No',1),@('speichern','Yes',1)){
  $script:asked=0;$script:n=0;$script:answer=$case[1];$script:sf=[Activator]::CreateInstance($SFTyp,[object[]]@([Activator]::CreateInstance((T 'Settings')),$null))
  if($case[2]){$SFTyp.GetField('S',$f).GetValue($script:sf).DimLevel=10}
  $tick=New-Object Windows.Forms.Timer;$tick.Interval=150
  $tick.add_Tick({$script:n++
    $u=@([Windows.Forms.Application]::OpenForms)|?{$_.GetType().Name -eq 'UnsavedForm'}
    if($u){$script:asked++;$u.DialogResult=$script:answer}
    elseif($script:n -eq 3){$script:sf.DialogResult='Cancel'}
    elseif($script:n -ge 20){$script:open=$true;[void](Still $script:sf);$script:sf.DialogResult='Abort'}})
  $tick.Start();$res=$script:sf.ShowDialog();$tick.Dispose();$script:sf.Dispose();"Schließen, $($case[0]): gefragt $($script:asked)x, Ergebnis $res"
}
foreach($l in 'de','en','fr','es','tr','pl'){
  [void](T 'Lang').GetMethod('Set',$f).Invoke($null,@($l))
  $form=[Activator]::CreateInstance((T 'SettingsForm'),[object[]]@([Activator]::CreateInstance((T 'Settings')),$null))
  $set=(T 'SettingsForm').GetField('S',$f).GetValue($form);$set.DimLevel=10;$set.Night=$true;$set.PauseMinutes=180;$set.IntroAlways=$true;$old=(T 'SettingsForm').GetField('Before',$f).GetValue($form)
  $u=[Activator]::CreateInstance((T 'UnsavedForm'),[object[]]@(,[string[]](T 'SettingsForm').GetMethod('Changes',$f).Invoke($form,@($old,$set))));$u.Show();for($k=0;$k -lt 5;$k++){Start-Sleep -Milliseconds 20;[Windows.Forms.Application]::DoEvents()};(Shot $u "ungespeichert-$l").Dispose();$u.Close();$u.Dispose()
  $form.Show()
  (T 'SettingsForm').GetField('tabs',$f).GetValue($form).Selected=4
  for($k=0;$k -lt 40;$k++){Start-Sleep -Milliseconds 20;[Windows.Forms.Application]::DoEvents()}
  (Shot $form "aufloesung-$l").Dispose()
  $set=(T 'SettingsForm').GetField('S',$f).GetValue($form);$set.ConfirmModes=$false;$q=[Activator]::CreateInstance((T 'SettingsForm'),[object[]]@($set,$null));$q.Show();(T 'SettingsForm').GetField('tabs',$f).GetValue($q).Selected=4
  for($k=0;$k -lt 40;$k++){Start-Sleep -Milliseconds 20;[Windows.Forms.Application]::DoEvents()};(Shot $q "sofort-$l").Dispose();(Still $q).Close();$q.Dispose()
  foreach($t in 2,5,6,7){(T 'SettingsForm').GetField('tabs',$f).GetValue($form).Selected=$t;for($k=0;$k -lt 30;$k++){Start-Sleep -Milliseconds 20;[Windows.Forms.Application]::DoEvents()};(Shot $form "reiter$t-$l").Dispose()}
  (Still $form).Close();$form.Dispose()
  $forms=[ordered]@{
    menue=[Activator]::CreateInstance((T 'ModeForm'),[object[]]@('AUFLÖSUNG 2',$modes,$now,$now,$true))
    presets=[Activator]::CreateInstance((T 'PresetForm'),[object[]]@($own,$modes,$now,'LAPTOP'))
    bildschirme=[Activator]::CreateInstance((T 'ScreensForm'),[object[]]@((T 'Hardware').GetProperty('Screens',$f).GetValue($null,$null),$null,$null))
    code=[Activator]::CreateInstance((T 'CodeDialog'),[object[]]@($modes,$code))
  }
  foreach($n in $forms.Keys){$w=$forms[$n];$w.Show();for($k=0;$k -lt 5;$k++){Start-Sleep -Milliseconds 20;[Windows.Forms.Application]::DoEvents()}
    (Shot $w "$n-$l").Dispose()
    if($n -eq 'presets'){(T 'PresetForm').GetField('search',$f).GetValue($w).Box.Text='valorant';[Windows.Forms.Application]::DoEvents();(Shot $w "valorant-$l").Dispose()}
    $w.Close();$w.Dispose()}
  $menu=[Activator]::CreateInstance((T 'TermMenu'))
  foreach($x in 'Einstellungen …','Nach Updates suchen','-','Beenden'){if($x -eq '-'){[void]$menu.Items.Add((New-Object Windows.Forms.ToolStripSeparator))}else{[void]$menu.Items.Add((T 'Lang').GetMethod('T',[type[]]@([string])).Invoke($null,@($x)))}}
  (T 'TermMenu').GetMethod('Style',$f).Invoke($menu,@());$menu.Show(200,200);$menu.Items[1].Select();[Windows.Forms.Application]::DoEvents();(Shot $menu "infobereich-$l").Dispose();$menu.Close();$menu.Dispose()
  $keep=(T 'KeepForm').GetConstructors($f)[0].Invoke(@([string[]]@('TESTBILD: 1280 X 960, 144 HZ'),[Windows.Forms.Screen]::PrimaryScreen.WorkingArea,[Drawing.SystemIcons]::Application,[Action[bool]]{param($b)}))
  $keep.Show();for($k=0;$k -lt 5;$k++){Start-Sleep -Milliseconds 20;[Windows.Forms.Application]::DoEvents()}
  (Shot $keep "frage-$l").Dispose();$keep.Answer($false);$keep.Dispose()
}
'FERTIG'
