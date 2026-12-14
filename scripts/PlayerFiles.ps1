function Test-ParallaxPlayerFiles {
    param([string]$OutputDir)
    return ((Test-Path -LiteralPath (Join-Path $OutputDir 'Parallax.exe') -PathType Leaf) -and
        (Test-Path -LiteralPath (Join-Path $OutputDir 'UnityPlayer.dll') -PathType Leaf) -and
        (Test-Path -LiteralPath (Join-Path $OutputDir 'Parallax_Data\globalgamemanagers') -PathType Leaf))
}
