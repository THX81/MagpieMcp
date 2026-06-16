# Modular MCP Tool Architecture Specification

## Overview

This document specifies the modular architecture for MagpieMcp's web search and fetch functionality. The system will support multiple backends and processing pipelines through configuration-driven design.

## System Goals

1. **Modularity**: Isolate different implementations behind well-defined interfaces
2. **Flexibility**: Support multiple search and fetch backends
3. **Configuration-Driven**: Tool behavior controlled through configuration
4. **Extensibility**: Easy addition of new backends without code changes
5. **Backward Compatibility**: Maintain existing functionality

## Architecture Components

### 1. Service Interfaces

#### Search Services
```csharp
public interface ISearchService
{
    Task<string> SearchAsync(string query, McpToolModel toolConfig, CancellationToken cancellationToken = default);
}
```

#### Fetch Services  
```csharp
public interface IFetchService
{
    Task<WebFetchResult> FetchAsync(string url, int maxChars = 12_000, CancellationToken cancellationToken = default);
}
```

### 2. Service Implementations

#### Search Service Implementations
- `DefaultSearchService` - Current HTTP-based implementation
- `SearXNGSearchService` - SearXNG-specific search implementation
- `ExternalSearchService` - Generic external API service

#### Fetch Service Implementations
- `DefaultFetchService` - Current AngleSharp + SmartReader implementation
- `PuppeteerFetchService` - JavaScript-rendering fetch service
- `Crawl4AIFetchService` - Crawl4AI-based fetch service

### 3. Configuration Model Extension

The configuration will be extended to support:

```json
{
  "McpTools": {
    "Tools": [
      {
        "Enabled": true,
        "Name": "web_search",
        "Description": "Performs a web search using configured backend",
        "ServiceType": "SearXNG", // or "External", "Default"
        "Pipeline": [
          {
            "Type": "http",
            "Config": {
              "urlTemplate": "http://localhost:8080/search?q={0}&format=json",
              "headers": { "x-api-key": "123" }
            }
          },
          {
            "Type": "security",
            "Config": {
              "sanitization": true
            }
          }
        ]
      },
      {
        "Enabled": true,
        "Name": "web_fetch",
        "Description": "Fetches web content using configured backend",
        "ServiceType": "Default", // or "Puppeteer", "Crawl4AI", "External"
        "Pipeline": [
          {
            "Type": "http",
            "Config": {
              "timeoutSeconds": 10,
              "headers": { "Accept": "text/html,application/xhtml+xml" }
            }
          },
          {
            "Type": "sanitization",
            "Config": {
              "removeScripts": true,
              "removeStyles": true
            }
          },
          {
            "Type": "extraction",
            "Config": {
              "engine": "SmartReader"
            }
          },
          {
            "Type": "conversion",
            "Config": {
              "toMarkdown": true
            }
          },
          {
            "Type": "security",
            "Config": {
              "promptInjectionDetection": true
            }
          }
        ]
      }
    ]
  }
}
```

### 4. Factory Pattern

A `ServiceFactory` will be implemented to select appropriate service implementations based on configuration:

```csharp
public class ServiceFactory
{
    public static ISearchService CreateSearchService(string serviceType, IConfiguration configuration)
    {
        return serviceType switch
        {
            "SearXNG" => new SearXNGSearchService(),
            "External" => new ExternalSearchService(),
            _ => new DefaultSearchService()
        };
    }
    
    public static IFetchService CreateFetchService(string serviceType, IConfiguration configuration)
    {
        return serviceType switch
        {
            "Puppeteer" => new PuppeteerFetchService(),
            "Crawl4AI" => new Crawl4AIFetchService(),
            "External" => new ExternalFetchService(),
            _ => new DefaultFetchService()
        };
    }
}
```

### 5. Pipeline Processing

Each tool will have a configurable pipeline that defines the processing steps:

```csharp
public class PipelineStep
{
    public string Type { get; set; } = string.Empty;
    public Dictionary<string, object> Config { get; set; } = [];
}

public class ToolPipelineModel
{
    public string Name { get; set; } = string.Empty;
    public List<PipelineStep> Steps { get; set; } = [];
}
```

## Implementation Roadmap

### Phase 1: Service Interface Definition
- Define abstract interfaces for search and fetch services
- Create default implementations maintaining current behavior

### Phase 2: Factory Implementation
- Implement factory pattern for service selection
- Update startup logic to use the factory

### Phase 3: New Service Implementations
- Implement SearXNG search service
- Implement Puppeteer-based fetch service
- Implement Crawl4AI fetch service

### Phase 4: Configuration Updates
- Extend configuration model to support pipeline definitions
- Update tool registration to handle new configurations

### Phase 5: Testing and Validation
- Ensure backward compatibility with existing configuration
- Test all new implementations
- Validate end-to-end functionality

## Backward Compatibility

The system will maintain full backward compatibility:
- Existing configuration files will continue to work
- Default service types will match current behavior
- New pipeline configurations will be optional

## Deployment Options

### Default Configuration (Current Behavior)
```json
{
  "ServiceType": "Default",
  "Pipeline": [
    // Current processing steps: http -> sanitization -> extraction -> conversion -> security
  ]
}
```

### SearXNG Configuration
```json
{
  "ServiceType": "SearXNG",
  "Pipeline": [
    // SearXNG-specific processing steps
  ]
}
```

### Puppeteer Configuration  
```json
{
  "ServiceType": "Puppeteer",
  "Pipeline": [
    // Puppeteer rendering pipeline
  ]
}
```

### Crawl4AI Configuration
```json
{
  "ServiceType": "Crawl4AI",
  "Pipeline": [
    // Crawl4AI processing pipeline
  ]
}
```

## Security Considerations

All implementations will maintain security features:
- Prompt injection detection and sanitization
- URL validation and SSRF protection  
- Content filtering and sanitization
- Rate limiting mechanisms

## Performance Considerations

- Asynchronous processing for all operations
- Caching where appropriate
- Configurable timeouts and limits
- Efficient resource usage in all implementations

This specification provides a foundation for a flexible, modular system that can evolve to support new backends while maintaining the robust security and functionality of the current implementation.