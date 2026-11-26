param(
    [string]$SourceImage = (Join-Path (Split-Path -Parent $PSScriptRoot) "assets\icon_source.jpg"),
    [string]$OutIco = (Join-Path (Split-Path -Parent $PSScriptRoot) "assets\app.ico"),
    [string]$PreviewPng = ""
)

$ErrorActionPreference = "Stop"

if (-not (Test-Path $SourceImage)) {
    throw "Source image not found: $SourceImage"
}

Add-Type -AssemblyName System.Drawing

$csharp = @"
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

public static class IconProcessor
{
    public static Bitmap ExtractCleanSubject(string path)
    {
        using (Bitmap srcOrig = new Bitmap(path))
        using (Bitmap bmp = new Bitmap(srcOrig.Width, srcOrig.Height, PixelFormat.Format32bppArgb))
        {
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.DrawImage(srcOrig, 0, 0, srcOrig.Width, srcOrig.Height);
            }

            int w = bmp.Width;
            int h = bmp.Height;
            BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            byte[] px = new byte[Math.Abs(bd.Stride) * h];
            Marshal.Copy(bd.Scan0, px, 0, px.Length);
            int stride = bd.Stride;

            // Flood-fill from outer border through neutral bright/shadow background pixels
            // Keeps internal white checkmarks completely untouched!
            bool[] isBg = new bool[w * h];
            Queue<int> q = new Queue<int>();

            Func<int, bool> isOuterBgCandidate = delegate(int idx)
            {
                int y = idx / w;
                int x = idx - y * w;
                int off = y * stride + x * 4;
                int b = px[off];
                int gVal = px[off + 1];
                int r = px[off + 2];
                int maxC = Math.Max(r, Math.Max(gVal, b));
                int minC = Math.Min(r, Math.Min(gVal, b));
                int sat = maxC - minC;
                if (y >= (int)(h * 0.68))
                {
                    return (sat <= 66 && maxC >= 165) || (minC >= 232 && sat <= 28);
                }
                return (sat <= 26 && minC >= 202) || (minC >= 242 && sat <= 14);
            };

            for (int x = 0; x < w; x++)
            {
                int topIdx = x;
                if (!isBg[topIdx] && isOuterBgCandidate(topIdx)) { isBg[topIdx] = true; q.Enqueue(topIdx); }
                int botIdx = (h - 1) * w + x;
                if (!isBg[botIdx] && isOuterBgCandidate(botIdx)) { isBg[botIdx] = true; q.Enqueue(botIdx); }
            }
            for (int y = 0; y < h; y++)
            {
                int leftIdx = y * w;
                if (!isBg[leftIdx] && isOuterBgCandidate(leftIdx)) { isBg[leftIdx] = true; q.Enqueue(leftIdx); }
                int rightIdx = y * w + (w - 1);
                if (!isBg[rightIdx] && isOuterBgCandidate(rightIdx)) { isBg[rightIdx] = true; q.Enqueue(rightIdx); }
            }

            while (q.Count > 0)
            {
                int cur = q.Dequeue();
                int cy = cur / w;
                int cx = cur - cy * w;
                if (cx > 0) { int n = cur - 1; if (!isBg[n] && isOuterBgCandidate(n)) { isBg[n] = true; q.Enqueue(n); } }
                if (cx + 1 < w) { int n = cur + 1; if (!isBg[n] && isOuterBgCandidate(n)) { isBg[n] = true; q.Enqueue(n); } }
                if (cy > 0) { int n = cur - w; if (!isBg[n] && isOuterBgCandidate(n)) { isBg[n] = true; q.Enqueue(n); } }
                if (cy + 1 < h) { int n = cur + w; if (!isBg[n] && isOuterBgCandidate(n)) { isBg[n] = true; q.Enqueue(n); } }
            }

            // Clear outer background pixels to transparent
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int idx = y * w + x;
                    int off = y * stride + x * 4;
                    if (isBg[idx])
                    {
                        px[off + 3] = 0;
                    }
                    else
                    {
                        // Soften 1px border halo next to transparent background
                        bool touchesBg = (x > 0 && isBg[idx - 1]) ||
                                         (x + 1 < w && isBg[idx + 1]) ||
                                         (y > 0 && isBg[idx - w]) ||
                                         (y + 1 < h && isBg[idx + w]);
                        if (touchesBg)
                        {
                            int b = px[off];
                            int gVal = px[off + 1];
                            int r = px[off + 2];
                            int maxC = Math.Max(r, Math.Max(gVal, b));
                            int minC = Math.Min(r, Math.Min(gVal, b));
                            int sat = maxC - minC;
                            if (sat < 35 && minC > 195)
                            {
                                px[off + 3] = 90;
                            }
                            else
                            {
                                px[off + 3] = 215;
                            }
                        }
                    }
                }
            }

            // Find tight bounding box of opaque pixels
            int minX = w, minY = h, maxX = -1, maxY = -1;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int off = y * stride + x * 4;
                    if (px[off + 3] >= 120)
                    {
                        if (x < minX) minX = x;
                        if (y < minY) minY = y;
                        if (x > maxX) maxX = x;
                        if (y > maxY) maxY = y;
                    }
                }
            }

            Marshal.Copy(px, 0, bd.Scan0, px.Length);
            bmp.UnlockBits(bd);

            if (maxX <= minX || maxY <= minY)
            {
                return (Bitmap)bmp.Clone();
            }

            int cropW = maxX - minX + 1;
            int cropH = maxY - minY + 1;
            int side = Math.Max(cropW, cropH);
            int pad = Math.Max(4, (int)Math.Round(side * 0.045));
            int canvasSize = side + pad * 2;

            Bitmap cropped = new Bitmap(canvasSize, canvasSize, PixelFormat.Format32bppArgb);
            using (Graphics cg = Graphics.FromImage(cropped))
            {
                cg.Clear(Color.Transparent);
                cg.SmoothingMode = SmoothingMode.HighQuality;
                cg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                cg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                int dx = pad + (side - cropW) / 2;
                int dy = pad + (side - cropH) / 2;
                cg.DrawImage(bmp, new Rectangle(dx, dy, cropW, cropH), new Rectangle(minX, minY, cropW, cropH), GraphicsUnit.Pixel);
            }
            return cropped;
        }
    }

    public static Bitmap ResizeFrame(Bitmap master, int size)
    {
        Bitmap dst = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(dst))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(master, 0, 0, size, size);
        }
        return dst;
    }
}
"@

Add-Type -TypeDefinition $csharp -ReferencedAssemblies System.Drawing

$master = [IconProcessor]::ExtractCleanSubject($SourceImage)
try {
    $outDir = Split-Path -Parent $OutIco
    if ($outDir -and -not (Test-Path $outDir)) {
        New-Item -ItemType Directory -Path $outDir -Force | Out-Null
    }

    $sizes = @(16, 24, 32, 48, 64, 128, 256)
    $pngBytesList = New-Object System.Collections.Generic.List[byte[]]

    foreach ($sz in $sizes) {
        $frame = [IconProcessor]::ResizeFrame($master, $sz)
        try {
            $ms = New-Object System.IO.MemoryStream
            try {
                $frame.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
                $pngBytesList.Add($ms.ToArray())
            }
            finally {
                $ms.Dispose()
            }
        }
        finally {
            $frame.Dispose()
        }
    }

    $fs = [System.IO.File]::Open($OutIco, [System.IO.FileMode]::Create, [System.IO.FileAccess]::Write)
    $bw = New-Object System.IO.BinaryWriter($fs)
    try {
        $bw.Write([uint16]0)
        $bw.Write([uint16]1)
        $bw.Write([uint16]$sizes.Count)

        $offset = 6 + 16 * $sizes.Count
        for ($i = 0; $i -lt $sizes.Count; $i++) {
            $sz = $sizes[$i]
            $bytes = $pngBytesList[$i]
            $dimByte = if ($sz -ge 256) { [byte]0 } else { [byte]$sz }
            $bw.Write($dimByte)
            $bw.Write($dimByte)
            $bw.Write([byte]0)
            $bw.Write([byte]0)
            $bw.Write([uint16]1)
            $bw.Write([uint16]32)
            $bw.Write([uint32]$bytes.Length)
            $bw.Write([uint32]$offset)
            $offset += $bytes.Length
        }

        for ($i = 0; $i -lt $sizes.Count; $i++) {
            $bw.Write($pngBytesList[$i])
        }
    }
    finally {
        $bw.Dispose()
        $fs.Dispose()
    }

    if ($PreviewPng) {
        $prevDir = Split-Path -Parent $PreviewPng
        if ($prevDir -and -not (Test-Path $prevDir)) {
            New-Item -ItemType Directory -Path $prevDir -Force | Out-Null
        }
        $canvas = New-Object System.Drawing.Bitmap(760, 420, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $pg = [System.Drawing.Graphics]::FromImage($canvas)
        $font = New-Object System.Drawing.Font("Microsoft YaHei UI", 10)
        try {
            $pg.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
            $darkBg = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(30, 32, 40))
            $lightBg = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(243, 244, 246))
            try {
                $pg.FillRectangle($lightBg, 0, 0, 380, 420)
                $pg.FillRectangle($darkBg, 380, 0, 380, 420)
            }
            finally {
                $darkBg.Dispose()
                $lightBg.Dispose()
            }

            $pg.DrawString("浅色背景 (256 / 48 / 32 / 24 / 16px)", $font, [System.Drawing.Brushes]::DimGray, 24, 16)
            $pg.DrawString("深色背景 (256 / 48 / 32 / 24 / 16px)", $font, [System.Drawing.Brushes]::Gainsboro, 404, 16)

            $previewSizes = @(256, 48, 32, 24, 16)
            $px = 62
            $f256 = [IconProcessor]::ResizeFrame($master, 256)
            try {
                $pg.DrawImageUnscaled($f256, $px, 54)
                $pg.DrawImageUnscaled($f256, $px + 380, 54)
            }
            finally { $f256.Dispose() }

            $smallX = 48
            foreach ($ss in @(48, 32, 24, 16)) {
                $sf = [IconProcessor]::ResizeFrame($master, $ss)
                try {
                    $sy = 336 + (48 - $ss) / 2
                    $pg.DrawImageUnscaled($sf, $smallX, [int]$sy)
                    $pg.DrawImageUnscaled($sf, $smallX + 380, [int]$sy)
                    $smallX += $ss + 24
                }
                finally { $sf.Dispose() }
            }

            $canvas.Save($PreviewPng, [System.Drawing.Imaging.ImageFormat]::Png)
        }
        finally {
            $font.Dispose()
            $pg.Dispose()
            $canvas.Dispose()
        }
    }
}
finally {
    $master.Dispose()
}

Write-Host ("Generated transparent multi-res icon from source {0} ({1} bytes)" -f $OutIco, (Get-Item $OutIco).Length)
