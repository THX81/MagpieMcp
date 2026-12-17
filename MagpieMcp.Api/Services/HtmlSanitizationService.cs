using System.Text.RegularExpressions;
using AngleSharp;
using AngleSharp.Html.Parser;
using MagpieMcp.Api.Models.Configuration;
using MagpieMcp.Api.Services.Abstract;

namespace MagpieMcp.Api.Services;

public partial class HtmlSanitizationService : IToolService
{
    private const string _tagsToRemove = "script, style, noscript, iframe, svg, canvas, template, link";
    private readonly ILogger<HtmlSanitizationService> _logger;

    public HtmlSanitizationService(ILogger<HtmlSanitizationService> logger)
    {
        _logger = logger;
    }

    public ToolServiceType ServiceType => ToolServiceType.HtmlSanitizationService;

    public async Task<string> ProcessAsync(string input, string original, ToolStepConfig config, CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string>? toolArgs = null)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return input;
        }

        var parser = new HtmlParser();
        var doc = await parser.ParseDocumentAsync(input);

        // Remove script, style, noscript, iframe, svg, canvas, template, link tags
        var elementsToRemove = doc.QuerySelectorAll(_tagsToRemove);
        foreach (var el in elementsToRemove)
        {
            el.Remove();
        }

        // Remove elements with display:none or visibility:hidden inline styles
        var styledElements = doc.QuerySelectorAll("[style]");
        foreach (var el in styledElements)
        {
            var style = el.GetAttribute("style") ?? "";
            if (HiddenRegex().IsMatch(style))
            {
                el.Remove();
            }
        }

        // Remove HTML comments
        RemoveComments(doc.Body);

        return doc.ToHtml();
        // try
        // {

        // }
        // catch (Exception ex)
        // {
        //     _logger.LogWarning(ex, "HTML sanitization of comments failed for input of length {Length}", input.Length);
        //     return doc.ToHtml();
        // }
    }

    /// <summary>
    /// Removes all HTML comment nodes from the document tree recursively.
    /// </summary>
    private static void RemoveComments(AngleSharp.Dom.INode? node)
    {
        if (node == null) return;

        // Use a queue-based approach to avoid modification during enumeration
        var queue = new Queue<AngleSharp.Dom.INode>();
        queue.Enqueue(node);

        while (queue.Count > 0)
        {
            var currentNode = queue.Dequeue();

            // Check if current node is a comment and remove it
            if (currentNode.NodeType == AngleSharp.Dom.NodeType.Comment)
            {
                // For comment nodes, we need to call Remove on the parent to remove the comment
                var parent = currentNode.Parent;
                parent?.RemoveChild(currentNode);
            }

            // Add children to queue for processing
            foreach (var child in currentNode.ChildNodes)
            {
                queue.Enqueue(child);
            }
        }
    }

    [GeneratedRegex(@"display\s*:\s*none|visibility\s*:\s*hidden|font-size\s*:\s*0", RegexOptions.IgnoreCase, "")]
    private static partial Regex HiddenRegex();
}