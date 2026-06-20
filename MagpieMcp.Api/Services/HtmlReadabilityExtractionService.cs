using System.Text;
using MagpieMcp.Api.Models.Configuration;
using MagpieMcp.Api.Services.Abstract;
using SmartReader;

namespace MagpieMcp.Api.Services;

public class HtmlReadabilityExtractionService : IToolService
{
    private readonly ILogger<HtmlReadabilityExtractionService> _logger;

    public HtmlReadabilityExtractionService(ILogger<HtmlReadabilityExtractionService> logger)
    {
        _logger = logger;
    }

    public ToolServiceType ServiceType => ToolServiceType.HtmlReadabilityExtractionService;

    public async Task<string> ProcessAsync(string input, string original, ToolStepConfig config, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return input;
        }

        var article = Reader.ParseArticle(original, input, null);

        foreach (var error in article.Errors)
        {
            _logger.LogWarning("Error parsing article {url}: {message}", original, error.Message);
        }

        if (!string.IsNullOrWhiteSpace(article.Content))
        {
            return ExtractArticleContent(article);
        }

        return input;
    }

    private static string ExtractArticleContent(Article article)
    {
        var sb = new StringBuilder();

        // --- Frontmatter from SmartReader Article properties ---
        sb.AppendLine("<section class=\"article-meta\">");
        if (!string.IsNullOrWhiteSpace(article.Title))
            sb.AppendLine($"  <p><strong>title</strong>: {Escape(article.Title)}</p>");
        if (!string.IsNullOrWhiteSpace(article.Author))
            sb.AppendLine($"  <p><strong>author</strong>: {Escape(article.Author)}</p>");
        if (!string.IsNullOrWhiteSpace(article.SiteName))
            sb.AppendLine($"  <p><strong>site</strong>: {Escape(article.SiteName)}</p>");
        if (!string.IsNullOrWhiteSpace(article.Language))
            sb.AppendLine($"  <p><strong>language</strong>: {article.Language}</p>");
        if (article.PublicationDate != DateTime.MinValue)
            sb.AppendLine($"  <p><strong>published</strong>: {article.PublicationDate:O}</p>");
        if (!string.IsNullOrWhiteSpace(article.Excerpt))
            sb.AppendLine($"  <p><strong>description</strong>: {Escape(article.Excerpt)}</p>");
        if (article.Uri is not null)
            sb.AppendLine($"  <p><strong>url</strong>: {article.Uri}</p>");
        if (!article.IsReadable)
            sb.AppendLine("  <p><strong>readable</strong>: false</p>");
        sb.AppendLine("</section>");
        sb.AppendLine("<hr>");

        var doc = new HtmlAgilityPack.HtmlDocument();
        doc.LoadHtml(article.Content);

        // Set dir attribute context if available (useful for RTL languages)
        if (!string.IsNullOrWhiteSpace(article.Dir))
            doc.DocumentNode.SetAttributeValue("dir", article.Dir);

        // Remove noise
        foreach (var tag in new[] { "script", "style", "noscript", "iframe", "svg", "nav", "header", "footer" })
        {
            foreach (var node in doc.DocumentNode.SelectNodes($"//{tag}")?.ToList() ?? [])
                node.Remove();
        }

        // Remove whitespace-only text nodes
        foreach (var node in doc.DocumentNode
            .DescendantsAndSelf()
            .Where(n => n.NodeType == HtmlAgilityPack.HtmlNodeType.Text 
                    && string.IsNullOrWhiteSpace(n.InnerText))
            .ToList())
        {
            node.Remove();
        }

        // Promote <meta itemprop> and <time itemprop> into visible text nodes
        // so the MD converter downstream receives them as readable content
        foreach (var node in doc.DocumentNode.SelectNodes("//meta[@itemprop and @content]")?.ToList() ?? [])
        {
            var itemprop = node.GetAttributeValue("itemprop", "");
            var content  = node.GetAttributeValue("content", "");
            var datetime  = node.GetAttributeValue("datetime", "");
            if (!string.IsNullOrWhiteSpace(itemprop))
            {
                if (!string.IsNullOrWhiteSpace(content))
                {
                    node.ParentNode.ReplaceChild(
                        HtmlAgilityPack.HtmlNode.CreateNode($"<span><strong>{itemprop}</strong>: {HtmlAgilityPack.HtmlEntity.Entitize(content)}</span>"),
                        node);
                }
                else if (!string.IsNullOrWhiteSpace(datetime))
                {
                    node.ParentNode.ReplaceChild(
                        HtmlAgilityPack.HtmlNode.CreateNode($"<span><strong>{itemprop}</strong>: {HtmlAgilityPack.HtmlEntity.Entitize(datetime)}</span>"),
                        node);
                }
            }
            else
            {
                node.Remove();
            }
        }

        // Extract article elements; fall back through semantic hierarchy
        var articles = doc.DocumentNode.SelectNodes("//article")
                    ?? doc.DocumentNode.SelectNodes("//main")
                    ?? doc.DocumentNode.SelectNodes("//*[@id='readability-page-1']");

        var htmlContent = articles is not null
        ? string.Join("\n\n", articles.Select(a => a.OuterHtml))
        : doc.DocumentNode.OuterHtml;

        sb.Append(htmlContent);
        var result = sb.ToString();
        return result;
    }

    private static string Escape(string value) => value.Replace("\\", "\\\\").Replace("\"", "\\\"");
}