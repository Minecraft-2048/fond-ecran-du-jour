# Construit « Fond d'écran du jour.exe » avec le compilateur C# du SDK .NET déjà installé.
# Le programme vise .NET Framework 4.8 (présent dans Windows 10 et 11) : un seul .exe, rien à installer.
param([string]$NomEssais = 'Essais')
$ErrorActionPreference = 'Stop'
$ici = $PSScriptRoot

$sdk = Get-ChildItem "$env:ProgramFiles\dotnet\sdk" -Directory | Where-Object { Test-Path "$($_.FullName)\Roslyn\bincore\csc.dll" } |
    Sort-Object { [version]($_.Name -replace '-.*$', '') } | Select-Object -Last 1
if (-not $sdk) { throw 'SDK .NET introuvable (dotnet\sdk\*\Roslyn\bincore\csc.dll).' }
$csc = "$($sdk.FullName)\Roslyn\bincore\csc.dll"
$ref = "${env:ProgramFiles(x86)}\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8"
if (-not (Test-Path "$ref\mscorlib.dll")) { throw "Assemblys de référence .NET 4.8 introuvables ($ref)." }

# --- icône : un écran avec un paysage (soleil, montagnes) et une étoile magique
$ico = Join-Path $ici 'src\icone.ico'
if (-not (Test-Path $ico)) {
    Add-Type -AssemblyName System.Drawing
    $images = @()
    foreach ($t in 16, 24, 32, 48, 64, 256) {
        $b = New-Object Drawing.Bitmap $t, $t
        $g = [Drawing.Graphics]::FromImage($b)
        $g.SmoothingMode = 'AntiAlias'
        $f = $t / 64.0
        function P($x, $y) { New-Object Drawing.PointF ([single]($x * $f)), ([single]($y * $f)) }
        # cadre de l'écran
        $g.FillRectangle((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(255, 34, 37, 46))), [single](3 * $f), [single](8 * $f), [single](58 * $f), [single](40 * $f))
        # ciel en dégradé
        $ciel = New-Object Drawing.Drawing2D.LinearGradientBrush (P 0 11), (P 0 45), ([Drawing.Color]::FromArgb(255, 80, 120, 230)), ([Drawing.Color]::FromArgb(255, 255, 160, 110))
        $g.FillRectangle($ciel, [single](6 * $f), [single](11 * $f), [single](52 * $f), [single](34 * $f))
        # soleil
        $g.FillEllipse((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(255, 255, 220, 90))), [single](34 * $f), [single](17 * $f), [single](13 * $f), [single](13 * $f))
        # montagnes
        $g.FillPolygon((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(255, 60, 70, 120))), [Drawing.PointF[]]@((P 6 45), (P 22 24), (P 36 45)))
        $g.FillPolygon((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(255, 40, 50, 95))), [Drawing.PointF[]]@((P 24 45), (P 42 28), (P 58 42), (P 58 45)))
        $g.FillPolygon((New-Object Drawing.SolidBrush ([Drawing.Color]::White)), [Drawing.PointF[]]@((P 22 24), (P 18.5 28.5), (P 25.5 28.5)))
        # pied de l'écran
        $g.FillRectangle((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(255, 34, 37, 46))), [single](26 * $f), [single](48 * $f), [single](12 * $f), [single](6 * $f))
        $g.FillRectangle((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(255, 34, 37, 46))), [single](18 * $f), [single](53 * $f), [single](28 * $f), [single](4 * $f))
        # étoile magique orange
        $o = [Drawing.Color]::FromArgb(255, 255, 140, 60)
        $g.FillPolygon((New-Object Drawing.SolidBrush $o), [Drawing.PointF[]]@((P 52 0), (P 55 9), (P 64 12), (P 55 15), (P 52 24), (P 49 15), (P 40 12), (P 49 9)))
        $g.Dispose()
        $m = New-Object IO.MemoryStream
        $b.Save($m, [Drawing.Imaging.ImageFormat]::Png)
        $images += , @($t, $m.ToArray())
        $b.Dispose()
    }
    $o = New-Object IO.MemoryStream
    $w = New-Object IO.BinaryWriter $o
    $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$images.Count)
    $pos = 6 + 16 * $images.Count
    foreach ($i in $images) {
        $c = [byte]($(if ($i[0] -ge 256) { 0 } else { $i[0] }))
        $w.Write($c); $w.Write($c); $w.Write([byte]0); $w.Write([byte]0)
        $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$i[1].Length); $w.Write([uint32]$pos)
        $pos += $i[1].Length
    }
    foreach ($i in $images) { $w.Write([byte[]]$i[1]) }
    [IO.File]::WriteAllBytes($ico, $o.ToArray())
}

# --- icône de l'extension Chrome (même dessin)
$icoExt = Join-Path $ici 'extension\icone128.png'
if (-not (Test-Path $icoExt)) {
    Add-Type -AssemblyName System.Drawing
    # l'entrée 256 px de l'icône est un PNG : on le lit directement dans le fichier .ico
    $o = [IO.File]::ReadAllBytes($ico); $nb = [BitConverter]::ToUInt16($o, 4); $png = $null
    for ($i = 0; $i -lt $nb; $i++) { $e = 6 + 16 * $i; if ($o[$e] -eq 0) { $png = $o[([BitConverter]::ToUInt32($o, $e + 12))..([BitConverter]::ToUInt32($o, $e + 12) + [BitConverter]::ToUInt32($o, $e + 8) - 1)] } }
    $grand = New-Object Drawing.Bitmap (New-Object IO.MemoryStream (, [byte[]]$png))
    $b = New-Object Drawing.Bitmap 128, 128
    $g = [Drawing.Graphics]::FromImage($b); $g.InterpolationMode = 'HighQualityBicubic'
    $g.DrawImage($grand, 0, 0, 128, 128); $g.Dispose()
    $b.Save($icoExt, [Drawing.Imaging.ImageFormat]::Png); $b.Dispose(); $grand.Dispose()
}
$ressources = Get-ChildItem "$ici\extension" -File | ForEach-Object { "-resource:$($_.FullName),extension/$($_.Name)" }

$noms = 'mscorlib', 'System', 'System.Core', 'System.Xml', 'WindowsBase', 'PresentationCore', 'System.Xaml',
    'System.Drawing', 'System.Windows.Forms', 'System.Web.Extensions', 'System.Security', 'Microsoft.CSharp'
$refs = $noms | ForEach-Object { "-r:$ref\$_.dll" }
$commun = @('-nologo', '-noconfig', '-nostdlib+', '-langversion:latest', '-optimize+', '-warn:4', '-nowarn:1701,1702', '-platform:anycpu', '-utf8output', '-codepage:65001', "-win32manifest:$ici\src\app.manifest")
$moteur = 'Reglages', 'Moteurs', 'Chrome', 'Images', 'Creation', 'Fenetre' | ForEach-Object { "$ici\src\$_.cs" }

New-Item -ItemType Directory -Force "$ici\obj" | Out-Null
& dotnet $csc @commun -target:exe "-out:$ici\obj\$NomEssais.exe" @refs @moteur "$ici\tests\Essais.cs"
if ($LASTEXITCODE -ne 0) { throw 'Les essais ne compilent pas.' }

$sortie = "$ici\Fond d'écran du jour.exe"
$neuf = "$ici\obj\Fond d'écran du jour.exe"
& dotnet $csc @commun -target:winexe "-out:$neuf" "-win32icon:$ico" @ressources @refs @moteur "$ici\src\Programme.cs"
if ($LASTEXITCODE -ne 0) { throw "L'appli ne compile pas." }
Get-ChildItem "$ici\*.ancien" -ErrorAction SilentlyContinue | Remove-Item -ErrorAction SilentlyContinue
if (Test-Path $sortie) {
    try { Remove-Item $sortie -ErrorAction Stop }
    catch {
        Move-Item $sortie "$ici\Fond d'écran du jour $(Get-Date -Format 'HHmmss').ancien"
        Write-Host "L'appli est ouverte : la nouvelle version servira à sa prochaine ouverture."
    }
}
Move-Item $neuf $sortie
Write-Host "OK : $sortie"
