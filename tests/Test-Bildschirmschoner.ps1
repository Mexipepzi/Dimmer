# Test des Bildschirmschoners unter Windows: nutzt die ScreenMoon.ps1 aus der ZIP unverändert, nur ohne den Programmstart.
# Ändert nichts am installierten ScreenMoon und zeigt nur kleine Fenster, nie das Vollbild.
$ErrorActionPreference='Stop'
$here=$PSScriptRoot; $x=Join-Path $here 'entpackt'; $out=Join-Path $here 'bilder'; $tmp=Join-Path $here 'daten'
if(Test-Path $x){Remove-Item $x -Recurse -Force}
New-Item -ItemType Directory -Force $out,$tmp | Out-Null
Expand-Archive (Join-Path $here 'ScreenMoon-Setup.zip') $x
$src=[IO.File]::ReadAllText("$x\ScreenMoon\Dateien\ScreenMoon.ps1")
$run='[ScreenMoon.Program]::Run($PSScriptRoot, $autostart)'
if(-not $src.Contains($run)){throw 'Startzeile fehlt'}
$body=$src.Replace($run,'').Replace('$PSCommandPath',"'x'") -replace '(?s)\r?\ncatch \{.*$',"`r`ncatch { throw }"
. ([scriptblock]::Create($body)); "Add-Type OK, PS $($PSVersionTable.PSVersion), Version $([ScreenMoon.Program]::Version)"
$asm=[ScreenMoon.Program].Assembly; $f=[Reflection.BindingFlags]'Static,Instance,Public,NonPublic'
function T($n){$asm.GetType("ScreenMoon.$n")}
function New($n,[object[]]$a){$c=(T $n).GetConstructors($f)|?{$_.GetParameters().Count -eq $a.Count}|Select-Object -First 1;$c.Invoke([object[]]@($a|%{if($null -eq $_){,$null}else{$_.PSObject.BaseObject}}))}
function Wait($ms){$q=[Diagnostics.Stopwatch]::StartNew();while($q.ElapsedMilliseconds -lt $ms){[Windows.Forms.Application]::DoEvents();Start-Sleep -Milliseconds 5}}
function Shot($c,$name){$b=New-Object Drawing.Bitmap $c.Width,$c.Height;$c.DrawToBitmap($b,(New-Object Drawing.Rectangle 0,0,$c.Width,$c.Height));$b.Save("$out\$name.png");$b.Dispose()}
function Screenshot($c,$name){$r=$c.RectangleToScreen($c.ClientRectangle);$b=New-Object Drawing.Bitmap $r.Width,$r.Height;$g=[Drawing.Graphics]::FromImage($b);$g.CopyFromScreen($r.Location,[Drawing.Point]::Empty,$r.Size);$g.Dispose();$b.Save("$out\$name.png");$b}
(T 'Program').GetField('BaseDir',$f).SetValue($null,$tmp)
[void](T 'Lang').GetMethod('Set',$f).Invoke($null,@('de'))
"Skalierung $((T 'Theme').GetField('Scale',$f).GetValue($null)), Arbeitsbereich $([Windows.Forms.Screen]::PrimaryScreen.WorkingArea)"

# Zeitzonen über icu.dll, Zeit, Atomuhr, Ortssuche, Wetter
foreach($z in 'Europe/Berlin','America/New_York','Asia/Dhaka','Asia/Kathmandu','Australia/Lord_Howe'){$i=(T 'AtomTime').GetMethod('Zone',$f).Invoke($null,@($z));"Zone $z -> $(if($i){$i.Id}else{'FEHLT'})"}
[void](T 'AtomTime').GetMethod('Refresh',$f).Invoke($null,@());Wait 4000
"Atomuhr: Quelle '$((T 'AtomTime').GetField('Source',$f).GetValue($null))', Abweichung $((T 'AtomTime').GetProperty('OffsetMs',$f).GetValue($null,$null)) ms, UTC $([DateTime]::new((T 'AtomTime').GetProperty('UtcTicks',$f).GetValue($null,$null)).ToString('HH:mm:ss.fffffff'))"
foreach($q in 'Dorfen','New York','Bangladesh','Köln'){try{$h=(T 'WeatherData').GetMethod('Search',$f).Invoke($null,@($q,'de'));"Suche $q : $($h.Count) Treffer, erster: $($h[0].Key) / $($h[0].Value.Zone)"}catch{"Suche $q FEHLER: $($_.Exception.InnerException.Message)"}}

function Show($scene,$w,$h){$form=New-Object Windows.Forms.Form;$form.FormBorderStyle='None';$form.StartPosition='Manual';$form.Location=New-Object Drawing.Point 20,20;$form.ClientSize=New-Object Drawing.Size $w,$h;$form.TopMost=$true;$form.ShowInTaskbar=$false
  $s=New 'Stage' @($scene,$false);$s.Dock='Fill';$s.Enabled=$false;$form.Controls.Add($s);$form.Show();$form}
$preset=(T 'Scene').GetMethod('Preset',$f)
$me=[Diagnostics.Process]::GetCurrentProcess()
foreach($n in 0..5){$form=Show ($preset.Invoke($null,@($n))) 960 540;Wait 2500;Shot $form.Controls[0] "vorlage$n"
  $me.Refresh();$c=$me.TotalProcessorTime.TotalMilliseconds;Wait 1500;$me.Refresh();"Vorlage $n : $([math]::Round(($me.TotalProcessorTime.TotalMilliseconds-$c)/15)) % eines Kerns bei 960x540";$form.Dispose()}

# ganzes Bild in Full HD zeichnen, ohne es zu zeigen
foreach($n in 0..5){$s=New 'Stage' @(($preset.Invoke($null,@($n))),$false);$s.Size=New-Object Drawing.Size 1920,1080;[void]$s.Handle;$b=New-Object Drawing.Bitmap 1920,1080;$r=New-Object Drawing.Rectangle 0,0,1920,1080;$s.DrawToBitmap($b,$r)
  $q=[Diagnostics.Stopwatch]::StartNew();foreach($k in 1..20){$s.DrawToBitmap($b,$r)};"Vorlage $n : $([math]::Round($q.Elapsed.TotalMilliseconds/20,1)) ms je Bild in 1920x1080";$b.Dispose();$s.Dispose()}

# Bild und Video dahinter
$pic=New-Object Drawing.Bitmap 400,300;$g=[Drawing.Graphics]::FromImage($pic);$g.Clear('DarkOrange');$g.Dispose();$pic.Save("$tmp\bild.png");$pic.Dispose()
foreach($case in @('bild',"$tmp\bild.png"),@('video',"$here\video-test.mp4"),@('kaputt',"$tmp\kaputt.mp4"),@('fehlt',"$tmp\gibtsnicht.mp4")){
  if($case[0] -eq 'kaputt'){[IO.File]::WriteAllText($case[1],'kein Video')}
  $s=$preset.Invoke($null,@(1));$s.Kind=1;$s.File=$case[1];$form=Show $s 960 540;$st=$form.Controls[0]
  Wait 2500;$a=Screenshot $form "$($case[0])-1";Wait 2400;$b=Screenshot $form "$($case[0])-2";$diff=0;for($i=0;$i -lt 960;$i+=16){for($j=0;$j -lt 540;$j+=16){if($a.GetPixel($i,$j) -ne $b.GetPixel($i,$j)){$diff++}}}
  $me.Refresh();$c=$me.TotalProcessorTime.TotalMilliseconds;Wait 1500;$me.Refresh()
  "$($case[0]) : Videoebene $($null -ne (T 'Stage').GetField('video',$f).GetValue($st)), Meldung '$((T 'Stage').GetField('problem',$f).GetValue($st))', geänderte Punkte $diff von 2040, $([math]::Round(($me.TotalProcessorTime.TotalMilliseconds-$c)/15)) % eines Kerns"
  $a.Dispose();$b.Dispose();$form.Dispose()}

# Export und Import: hin und zurück, Passwort und Dateipfad bleiben draußen, Verändertes wird abgelehnt
$write=(T 'Package').GetMethod('Write',$f);$read=(T 'Package').GetMethod('Read',$f);$all=(T 'Part').GetField('All',$f).GetValue($null);$design=(T 'Part').GetProperty('Design',$f).GetValue($null,$null)
$only=[Activator]::CreateInstance($all.GetType());[void]$only.Add($design)
function Read($text){$a=New-Object object[] 2;$a[0]=[string]$text;$read.Invoke($null,$a)}
function Write-Package($name,$settings,$parts){$a=New-Object object[] 3;$a[0]=[string]$name;$a[1]=$settings.PSObject.BaseObject;$a[2]=$parts.PSObject.BaseObject;$write.Invoke($null,$a)}
$full=[Activator]::CreateInstance((T 'Settings'));$full.NormalLevel=81;$full.ScenePass='1;2;3';$full.Scene=$preset.Invoke($null,@(1));$full.Scene.Kind=1;$full.Scene.File='C:\Users\x\b.png'
$code=Write-Package 'Test ä' $full $all;$r=Read "Hallo $code.";$link=(T 'Package').GetMethod('Link',$f).Invoke($null,@($code))
"Paket : $($code.Length) Zeichen, Name '$($r.Name)', Teile $($r.Parts.Count) von $($all.Count), Normal $($r.Values.NormalLevel), ohne Passwort $($r.Values.ScenePass -eq ''), ohne Pfad $($r.Values.Scene.File -eq ''), Link $($link.Length) Zeichen, lesbar $($null -ne (Read $link)), verändert abgelehnt $($null -eq (Read $code.Replace(';',';A')))"
[IO.File]::WriteAllText("$here\testlink.txt",$link)

# Passwortfrage in einem kleinen Fenster, mit echten Tastennachrichten
Add-Type 'using System;using System.Runtime.InteropServices;public static class Msg{[DllImport("user32.dll")]public static extern bool PostMessage(IntPtr h,uint m,IntPtr w,IntPtr l);[DllImport("user32.dll")]public static extern bool PrintWindow(IntPtr h,IntPtr dc,uint flags);}'
function Key($h,$vk){[void][Msg]::PostMessage($h,0x100,[IntPtr]$vk,[IntPtr]1);[void][Msg]::PostMessage($h,0x101,[IntPtr]$vk,[IntPtr]0xC0000001L);Wait 150}
$make=(T 'Password').GetMethod('Make',$f);$q=[Diagnostics.Stopwatch]::StartNew();$stored=$make.Invoke($null,@('abcd'));"Prüfwert: $($q.ElapsedMilliseconds) ms, Länge $($stored.Length)"
foreach($pic in '',"$here\video-test.mp4"){
  $s=$preset.Invoke($null,@(1));if($pic){$s.Kind=1;$s.File=$pic}
  $bf=New 'BlackForm' @((New-Object Drawing.Rectangle 20,20,960,540),$s);$script:open=0
  $bf.Ask=[Action]{$bf.ShowPanel($stored,[Action]{$script:open++})};$bf.Show();$bf.Activate();Wait 1500
  $before=$bf.Asking;Key $bf.Handle 65;$panel=(T 'BlackForm').GetField('panel',$f).GetValue($bf);$box=$panel.Field.Box
  $first=$box.Text;foreach($k in 66,67){Key $box.Handle $k};$typed=$box.Text;Key $box.Handle 13;$wrong=$script:open;$b=New-Object Drawing.Bitmap $bf.Width,$bf.Height;$g=[Drawing.Graphics]::FromImage($b);$dc=$g.GetHdc();[void][Msg]::PrintWindow($bf.Handle,$dc,2);$g.ReleaseHdc($dc);$g.Dispose()      # so, wie Windows es zeigt, auch verdeckt
  $b.Save("$out\passwort$(if($pic){'-video'}).png");$b.Dispose()
  foreach($k in 65,66,67,68){Key $box.Handle $k};Key $box.Handle 13;$right=$script:open;Key $box.Handle 27
  "Passwortfrage $(if($pic){'über Video'}else{'über Uhren'}) : vorher $before, erste Taste '$first', getippt '$typed', falsch öffnet $wrong, richtig öffnet $right, nach Esc sichtbar $($bf.Asking)"
  if(-not $pic){(T 'BlackScreen').GetField('Raise',$f).GetValue($null).Invoke($bf.Handle);(T 'BlackScreen').GetField('Nudge',$f).GetValue($null).Invoke();'Nach vorn holen: Aufrufe ok'}
  $bf.Dispose()}

# Fenster
foreach($l in 'de','en','fr'){
  [void](T 'Lang').GetMethod('Set',$f).Invoke($null,@($l))
  $e=(T 'SceneForm').GetConstructors($f)|?{$_.GetParameters()[2].ParameterType -eq [bool]}|%{$_.Invoke(@($preset.Invoke($null,@(1)),$null,$false))}
  $e.Show();Wait 800;Shot $e "gestalten-$l";"Gestalten $l : $($e.Size)"
  $st=(T 'SceneForm').GetField('stage',$f).GetValue($e);$st.Pick(4);Wait 200;Shot $e "gestalten-wetter-$l";$st.Pick(-1);Wait 200;Shot $e "gestalten-hintergrund-$l";$e.Dispose()
  $sf=New 'SettingsForm' @([Activator]::CreateInstance((T 'Settings')),$null);$sf.Show();(T 'SettingsForm').GetField('tabs',$f).GetValue($sf).Selected=5;Wait 900;Shot $sf "reiter-$l"
  (T 'SettingsForm').GetField('tabs',$f).GetValue($sf).Selected=6;Wait 900;Shot $sf "system-$l";(T 'SettingsForm').GetField('Quiet',$f).SetValue($sf,$true);$sf.Dispose()
  $v=New 'PasswordForm' @($true);$v.Show();Wait 300;Shot $v "passwort-$l";$v.Dispose()
  $v=New 'ExportForm' @($full,$null);$v.Show();Wait 400;Shot $v "export-$l";$v.Dispose()
  $sf=New 'SettingsForm' @([Activator]::CreateInstance((T 'Settings')),$null);$list=[Delegate]::CreateDelegate((T 'ImportForm').GetConstructors($f)[0].GetParameters()[2].ParameterType,$sf,(T 'SettingsForm').GetMethod('Changes',$f))
  $v=New 'ImportForm' @($code,[Activator]::CreateInstance((T 'Settings')),$list);$v.Show();Wait 600;Shot $v "import-$l";$v.Dispose();$sf.Dispose()
  $v=New 'SceneCodeForm' @((Write-Package 'Test' $full $only));$v.Show();Wait 400;Shot $v "code-$l";$v.Dispose()
  $v=New 'GalleryForm' @();$v.Show();Wait 300;Shot $v "vorlagen-$l";$v.Dispose()
}
'FERTIG'
