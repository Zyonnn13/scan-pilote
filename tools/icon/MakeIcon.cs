using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using ScanPilotes.Ui;

/// <summary>
/// Fabrique assets\app.ico (16 à 256 px) et assets\logo.png (512 px, pour GitHub)
/// avec le dessin du logo de l'app elle-même (Icons.AppIcon) : un seul dessin à tenir à jour.
/// Usage : MakeIcon.exe app.ico logo.png
/// </summary>
static class MakeIcon
{
    static int Main(string[] args)
    {
        int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 256 };
        var images = new List<byte[]>();
        foreach (int s in sizes) images.Add(Png(s));

        using (var bw = new BinaryWriter(File.Create(args[0])))
        {
            bw.Write((ushort)0);
            bw.Write((ushort)1);
            bw.Write((ushort)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                byte dim = (byte)(sizes[i] >= 256 ? 0 : sizes[i]);
                bw.Write(dim);
                bw.Write(dim);
                bw.Write((byte)0);
                bw.Write((byte)0);
                bw.Write((ushort)1);
                bw.Write((ushort)32);
                bw.Write((uint)images[i].Length);
                bw.Write((uint)offset);
                offset += images[i].Length;
            }
            foreach (byte[] img in images) bw.Write(img);
        }
        if (args.Length > 1) File.WriteAllBytes(args[1], Png(512));
        Console.WriteLine("Icône écrite : " + args[0]);
        return 0;
    }

    static byte[] Png(int size)
    {
        using (var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb))
        {
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                Icons.AppIcon(g, new RectangleF(0, 0, size, size));
            }
            using (var ms = new MemoryStream())
            {
                bmp.Save(ms, ImageFormat.Png);
                return ms.ToArray();
            }
        }
    }
}
