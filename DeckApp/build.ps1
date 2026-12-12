$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$sdk  = "$env:LOCALAPPDATA\Android\Sdk"
$jdk  = (Get-ChildItem "C:\Program Files\Microsoft\jdk-17*" | Select-Object -First 1).FullName
$env:JAVA_HOME = $jdk
$bt   = "$sdk\build-tools\34.0.0"
$jar  = "$sdk\platforms\android-34\android.jar"
$out  = "$root\build"; $dist = "$root\..\dist"
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory "$out\gen","$out\classes","$out\res\mipmap-mdpi",$dist -Force | Out-Null

# icone simples gerado por codigo
Add-Type -AssemblyName System.Drawing
$bmp = New-Object System.Drawing.Bitmap 96,96
$g = [System.Drawing.Graphics]::FromImage($bmp); $g.SmoothingMode='AntiAlias'
$g.Clear([System.Drawing.Color]::FromArgb(11,13,18))
$cols = '#3b82f6','#dc2626','#16a34a','#f59e0b','#7c3aed','#0f766e'
for($i=0;$i -lt 6;$i++){ $x=12+($i%3)*26; $y=22+[math]::Floor($i/3)*28
  $br = New-Object System.Drawing.SolidBrush ([System.Drawing.ColorTranslator]::FromHtml($cols[$i]))
  $g.FillRectangle($br,$x,$y,22,22) }
$bmp.Save("$out\res\mipmap-mdpi\ic_launcher.png",[System.Drawing.Imaging.ImageFormat]::Png)

& "$bt\aapt2.exe" compile --dir "$out\res" -o "$out\res.zip"
& "$bt\aapt2.exe" link -I $jar --manifest "$root\AndroidManifest.xml" --java "$out\gen" `
    --min-sdk-version 21 --target-sdk-version 34 -o "$out\base.apk" "$out\res.zip"

$src = @(Get-ChildItem "$root\src","$out\gen" -Recurse -Filter *.java | ForEach-Object FullName)
& "$jdk\bin\javac.exe" -encoding UTF-8 -source 8 -target 8 -classpath $jar -d "$out\classes" $src
$cls = @(Get-ChildItem "$out\classes" -Recurse -Filter *.class | ForEach-Object FullName)
& "$bt\d8.bat" --lib $jar --min-api 21 --output $out @cls

# adiciona classes.dex ao apk
Push-Location $out
& "$jdk\bin\jar.exe" uf base.apk classes.dex
Pop-Location

& "$bt\zipalign.exe" -f 4 "$out\base.apk" "$out\aligned.apk"
$ks = "$root\debug.keystore"
if (-not (Test-Path $ks)) {
  & "$jdk\bin\keytool.exe" -genkeypair -keystore $ks -storepass deckpc123 -keypass deckpc123 -alias deck -keyalg RSA -keysize 2048 -validity 10000 -dname "CN=DeckPC" | Out-Null
}
& "$bt\apksigner.bat" sign --ks $ks --ks-pass pass:deckpc123 --key-pass pass:deckpc123 --out "$dist\DeckPC.apk" "$out\aligned.apk"
& "$bt\apksigner.bat" verify "$dist\DeckPC.apk"
Get-Item "$dist\DeckPC.apk" | Select-Object Name, Length
