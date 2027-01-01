using System;
using System.IO;
using PdfSharp.Fonts;

namespace FleetPilot.Web.Services
{
    /// <summary>Gives the PDF reports Windows' own Arial.</summary>
    public class PdfFonts : IFontResolver
    {
        public FontResolverInfo ResolveTypeface(string family, bool bold, bool italic) => new FontResolverInfo(bold ? "arialbd.ttf" : "arial.ttf", false, italic);

        public byte[] GetFont(string file) => File.ReadAllBytes(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), file));

        public static void Register()
        {
            if (GlobalFontSettings.FontResolver == null) GlobalFontSettings.FontResolver = new PdfFonts();
        }
    }
}
