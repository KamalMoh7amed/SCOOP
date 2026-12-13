using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.Versioning;
using QRCoder;
using Scope.Application.Interfaces;

namespace Scope.Infrastructure.Tickets;

/// <summary>
/// The ticket is the event artwork (Tickets/ticket-base.jpg) with three things printed on it:
/// the QR inside the white box on the right, the ticket number inside the TICKET NO. box under it,
/// and the attendee name inside the bar with the person icon.
/// To use new artwork, replace ticket-base.jpg and adjust the rectangles below (pixels of that image).
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class TicketRenderer : ITicketRenderer
{
    const int BaseW = 1280, BaseH = 640;
    static readonly Rectangle QrBox = new(1050, 126, 184, 184);
    static readonly Rectangle NoBox = new(1070, 432, 144, 46);
    static readonly Rectangle NameBox = new(240, 478, 486, 58);
    static readonly Color Navy = Color.FromArgb(0x0D, 0x39, 0x60);

    static readonly Lazy<byte[]> Art = new(() =>
    {
        using var s = typeof(TicketRenderer).Assembly.GetManifestResourceStream("Scope.Infrastructure.Tickets.ticket-base.jpg")
            ?? throw new InvalidOperationException("ticket-base.jpg is missing from the build");
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return ms.ToArray();
    });

    public byte[] RenderTicket(string name, string ticketCode, string qrPayload)
    {
        using var art = Image.FromStream(new MemoryStream(Art.Value));
        using var bmp = new Bitmap(BaseW, BaseH, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(art, new Rectangle(0, 0, BaseW, BaseH));

            // QR, drawn 1:1 (no scaling) so the modules stay sharp
            var (png, side) = QrPng(qrPayload, QrBox.Width);
            using (var qrImg = Image.FromStream(new MemoryStream(png)))
            {
                var x = QrBox.X + (QrBox.Width - side) / 2;
                var y = QrBox.Y + (QrBox.Height - side) / 2;
                g.DrawImage(qrImg, new Rectangle(x, y, side, side));
            }

            using var brush = new SolidBrush(Navy);
            using var sf = new StringFormat
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center,
                FormatFlags = StringFormatFlags.NoWrap,
                Trimming = StringTrimming.EllipsisCharacter,
            };
            DrawFitted(g, ticketCode, NoBox, brush, sf, 26f, 12f);
            DrawFitted(g, (name ?? "").Trim(), NameBox, brush, sf, 34f, 13f);
        }
        using var outMs = new MemoryStream();
        var jpeg = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
        using var pars = new EncoderParameters(1);
        pars.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 88L);
        bmp.Save(outMs, jpeg, pars);
        return outMs.ToArray();
    }

    static void DrawFitted(Graphics g, string text, Rectangle box, Brush brush, StringFormat sf, float maxPx, float minPx)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        for (var px = maxPx; px >= minPx; px -= 1f)
        {
            using var font = new Font(FontFamily, px, FontStyle.Bold, GraphicsUnit.Pixel);
            if (g.MeasureString(text, font, int.MaxValue, sf).Width <= box.Width || px <= minPx)
            {
                var rect = new RectangleF(box.X, box.Y, box.Width, box.Height);
                g.DrawString(text, font, brush, rect, sf);
                return;
            }
        }
    }

    static FontFamily FontFamily
    {
        get
        {
            try { return new FontFamily("Arial"); }
            catch { return FontFamily_Generic; }
        }
    }
    static readonly FontFamily FontFamily_Generic = System.Drawing.FontFamily.GenericSansSerif;

    /// <summary>QR as PNG plus the side length it should be drawn at (module-aligned, inside <paramref name="maxSide"/>).</summary>
    static (byte[] png, int side) QrPng(string payload, int maxSide)
    {
        using var gen = new QRCodeGenerator();
        using var data = gen.CreateQrCode(payload, QRCodeGenerator.ECCLevel.M);
        var modules = data.ModuleMatrix.Count;          // includes the quiet zone
        var ppm = Math.Max(1, maxSide / modules);
        var png = new PngByteQRCode(data).GetGraphic(ppm, new byte[] { 0x0D, 0x39, 0x60, 0xFF }, new byte[] { 255, 255, 255, 255 });
        return (png, modules * ppm);
    }
}
