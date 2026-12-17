// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;

namespace Bones.Core;

/// <summary>
/// A picture made ready for the Windows clipboard (V-50's "copy the view"):
/// the device-independent bitmap that Windows programs paste (CF_DIB), 32
/// bits a pixel, rows from the bottom up, blue-green-red-alpha.
/// </summary>
public static class ClipboardPicture
{
    /// <summary>The size of the bitmap's heading (a BITMAPINFOHEADER).</summary>
    public const int HeadingSize = 40;

    /// <summary>The bitmap for a picture given as rows from the top, four bytes a pixel, red-green-blue-alpha.</summary>
    public static byte[] Dib(int width, int height, byte[] rgba)
    {
        if (width <= 0 || height <= 0 || rgba.Length < width * height * 4) throw new ArgumentException("The picture's size does not match its pixels.");
        int imageSize = width * height * 4;
        byte[] dib = new byte[HeadingSize + imageSize];
        void Int(int at, int value) => BitConverter.GetBytes(value).CopyTo(dib, at);
        void Short(int at, short value) => BitConverter.GetBytes(value).CopyTo(dib, at);
        Int(0, HeadingSize);
        Int(4, width);
        Int(8, height);             // positive: the rows go from the bottom up
        Short(12, 1);               // planes
        Short(14, 32);              // bits a pixel
        Int(16, 0);                 // BI_RGB: not compressed
        Int(20, imageSize);
        Int(24, 2835);              // 72 dots an inch, as pixels a metre
        Int(28, 2835);
        for (int row = 0; row < height; row++)
        {
            int from = (height - 1 - row) * width * 4, to = HeadingSize + row * width * 4;
            for (int x = 0; x < width; x++)
            {
                int f = from + x * 4, t = to + x * 4;
                dib[t] = rgba[f + 2];
                dib[t + 1] = rgba[f + 1];
                dib[t + 2] = rgba[f];
                dib[t + 3] = rgba[f + 3];
            }
        }
        return dib;
    }
}
