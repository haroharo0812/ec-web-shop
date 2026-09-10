using System.Text;
using EcShop.Core.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EcShop.Web.Controllers;

/// <summary>
/// 商品画像を返す。ImageUrl が設定されていればそこへリダイレクトし、
/// 未設定の場合は商品名から生成したプレースホルダー画像（SVG）をその場で描いて返す。
/// 外部サイトへ画像を取りに行かないので、ネットワークが無くても表示できる。
/// </summary>
[Route("image")]
public class ImageController(EcShopDbContext db) : Controller
{
    private static readonly (string From, string To)[] Palettes =
    [
        ("#2f7fb0", "#17415e"),
        ("#3f8f7a", "#1c5548"),
        ("#b0763a", "#6d4519"),
        ("#8b6bb0", "#4b3570"),
        ("#b05a5a", "#6d2c2c"),
        ("#5a7bb0", "#2f4570"),
        ("#7ba03f", "#44601f"),
        ("#b0568f", "#6d2f57"),
    ];

    /// <summary>商品画像。</summary>
    [HttpGet("product/{id:int}")]
    [ResponseCache(Duration = 3600, Location = ResponseCacheLocation.Any)]
    public async Task<IActionResult> Product(int id)
    {
        var product = await db.Products.AsNoTracking()
            .Where(p => p.Id == id)
            .Select(p => new { p.Id, p.Name, p.Code, p.ImageUrl, CategoryName = p.Category!.Name })
            .FirstOrDefaultAsync();

        if (product is null) return NotFound();
        if (!string.IsNullOrWhiteSpace(product.ImageUrl)) return Redirect(product.ImageUrl);

        var palette = Palettes[Math.Abs(product.Code.GetHashCode(StringComparison.Ordinal)) % Palettes.Length];
        var svg = BuildPlaceholder(product.Name, product.CategoryName, product.Code, palette.From, palette.To);
        return Content(svg, "image/svg+xml", Encoding.UTF8);
    }

    /// <summary>商品名を折り返してプレースホルダー SVG を組み立てる。</summary>
    private static string BuildPlaceholder(string name, string category, string code, string from, string to)
    {
        var lines = WrapText(name, 13, 3);
        var sb = new StringBuilder();
        sb.Append("""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 400 300" width="400" height="300" role="img">""");
        sb.Append($"""<defs><linearGradient id="g" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="{from}"/><stop offset="1" stop-color="{to}"/></linearGradient></defs>""");
        sb.Append("""<rect width="400" height="300" fill="url(#g)"/>""");
        sb.Append("""<circle cx="340" cy="60" r="90" fill="#ffffff" opacity="0.07"/>""");
        sb.Append("""<circle cx="60" cy="260" r="70" fill="#ffffff" opacity="0.05"/>""");
        sb.Append($"""<text x="24" y="42" fill="#ffffff" opacity="0.75" font-family="sans-serif" font-size="13" letter-spacing="1">{Escape(category)}</text>""");

        var startY = 150 - ((lines.Count - 1) * 15);
        foreach (var line in lines)
        {
            sb.Append($"""<text x="24" y="{startY}" fill="#ffffff" font-family="sans-serif" font-size="24" font-weight="700">{Escape(line)}</text>""");
            startY += 32;
        }

        sb.Append($"""<text x="24" y="272" fill="#ffffff" opacity="0.6" font-family="monospace" font-size="13">{Escape(code)}</text>""");
        sb.Append("</svg>");
        return sb.ToString();
    }

    private static List<string> WrapText(string text, int perLine, int maxLines)
    {
        var lines = new List<string>();
        for (var i = 0; i < text.Length && lines.Count < maxLines; i += perLine)
        {
            var take = Math.Min(perLine, text.Length - i);
            var chunk = text.Substring(i, take);
            if (lines.Count == maxLines - 1 && i + take < text.Length)
                chunk = chunk[..Math.Max(1, chunk.Length - 1)] + "…";
            lines.Add(chunk);
        }
        return lines.Count == 0 ? [text] : lines;
    }

    private static string Escape(string value) => System.Net.WebUtility.HtmlEncode(value);
}
