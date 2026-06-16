using AngleSharp;
using AngleSharp.Html.Parser;
using MagpieMcp.Api.Models.Configuration;
using MagpieMcp.Api.Services.Abstract;
using System.Text.RegularExpressions;

namespace MagpieMcp.Api.Services;

public class HtmlSanitizationService : IToolService
{
    private readonly ILogger<HtmlSanitizationService> _logger;

    public HtmlSanitizationService(ILogger<HtmlSanitizationService> logger)
    {
        _logger = logger;
    }

    public ToolServiceType ServiceType => ToolServiceType.HtmlSanitizationService;

    public async Task<string> ProcessAsync(string input, ToolStepConfig config, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(input))
            return input;

        try
        {
            var parser = new HtmlParser();
            var doc = await parser.ParseDocumentAsync(input);

            // Remove script, style, noscript, iframe, svg, canvas, template, link tags
            var tagsToRemove = "script, style, noscript, iframe, svg, canvas, template, link";
            var elementsToRemove = doc.QuerySelectorAll(tagsToRemove);
            foreach (var el in elementsToRemove)
            {
                el.Remove();
            }

            // Remove elements with display:none or visibility:hidden inline styles
            var styledElements = doc.QuerySelectorAll("[style]");
            foreach (var el in styledElements)
            {
                var style = el.GetAttribute("style") ?? "";
                if (IsHiddenStyle(style))
                {
                    el.Remove();
                }
            }

            // Remove HTML comments
            RemoveComments(doc.Body);

            return doc.ToHtml();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "HTML sanitization failed for input of length {Length}", input.Length);
            return input;
        }
    }

    private static bool IsHiddenStyle(string style)
    {
        return Regex.IsMatch(style, @"display\s*:\s*none|visibility\s*:\s*hidden|font-size\s*:\s*0", RegexOptions.IgnoreCase);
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
                ((AngleSharp.Dom.IElement)currentNode).Remove();
            }

            // Add children to queue for processing
            foreach (var child in currentNode.ChildNodes)
            {
                queue.Enqueue(child);
            }
        }
    }
}