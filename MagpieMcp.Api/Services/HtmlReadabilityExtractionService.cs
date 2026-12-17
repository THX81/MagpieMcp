using System.Text;
using AngleSharp.Html.Parser;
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

    public async Task<string> ProcessAsync(string input, string original, ToolStepConfig config, CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string>? toolArgs = null)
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
        if (article.PublicationDate.HasValue)
            sb.AppendLine($"  <p><strong>published</strong>: {article.PublicationDate:O}</p>");
        if (!string.IsNullOrWhiteSpace(article.Excerpt))
            sb.AppendLine($"  <p><strong>description</strong>: {Escape(article.Excerpt)}</p>");
        if (article.Uri is not null)
            sb.AppendLine($"  <p><strong>url</strong>: {article.Uri}</p>");
        if (!article.IsReadable)
            sb.AppendLine("  <p><strong>readable</strong>: false</p>");
        sb.AppendLine("</section>");
        sb.AppendLine("<hr>");

        var doc = new HtmlParser().ParseDocument(article.Content);

        // Set dir attribute context if available (useful for RTL languages)
        if (!string.IsNullOrWhiteSpace(article.Dir))
            doc.DocumentElement.SetAttribute("dir", article.Dir);

        // Remove noise
        foreach (var node in doc.QuerySelectorAll("script, style, noscript, iframe, svg, nav, header, footer"))
            node.Remove();

        // Remove whitespace-only text nodes
        foreach (var node in (doc.Body is null
                    ? []
                    : CollectNodes(doc.Body).Where(n => n.NodeType == AngleSharp.Dom.NodeType.Text
                        && string.IsNullOrWhiteSpace(n.TextContent)).ToList()))
        {
            node.Parent?.RemoveChild(node);
        }

        // Promote <meta itemprop> into visible text nodes
        // so the MD converter downstream receives them as readable content
        foreach (var node in doc.QuerySelectorAll("meta[itemprop][content], time[itemprop][datetime]").ToList())
        {
            var itemprop = node.GetAttribute("itemprop") ?? "";
            var content  = node.GetAttribute("content") ?? "";
            var datetime = node.GetAttribute("datetime") ?? "";
            var value = !string.IsNullOrWhiteSpace(content) ? content
                      : !string.IsNullOrWhiteSpace(datetime) ? datetime
                      : null;
            if (!string.IsNullOrWhiteSpace(itemprop) && value is not null)
            {
                node.Parent?.ReplaceChild(CreateLabelledSpan(doc, itemprop, value), node);
            }
            else
            {
                node.Remove();
            }
        }

        // Extract article elements; fall back through semantic hierarchy
        var articles = doc.QuerySelectorAll("article");
        if (articles.Length == 0)
            articles = doc.QuerySelectorAll("main");
        if (articles.Length == 0)
            articles = doc.QuerySelectorAll("[id='readability-page-1']");

        var htmlContent = articles.Length > 0
        ? string.Join("\n\n", articles.Select(a => a.OuterHtml))
        : doc.DocumentElement.OuterHtml;

        sb.Append(htmlContent);
        var result = sb.ToString();
        return result;
    }

    private static AngleSharp.Dom.IElement CreateLabelledSpan(AngleSharp.Dom.IDocument doc, string label, string value)
    {
        var span = doc.CreateElement("span");
        var strong = doc.CreateElement("strong");
        strong.TextContent = label;
        span.AppendChild(strong);
        span.AppendChild(doc.CreateTextNode($": {value}"));
        return span;
    }

    private static IEnumerable<AngleSharp.Dom.INode> CollectNodes(AngleSharp.Dom.INode root)
    {
        foreach (var child in root.ChildNodes)
        {
            yield return child;
            foreach (var descendant in CollectNodes(child))
                yield return descendant;
        }
    }

    private static string Escape(string value) => value.Replace("\\", "\\\\").Replace("\"", "\\\"");
}