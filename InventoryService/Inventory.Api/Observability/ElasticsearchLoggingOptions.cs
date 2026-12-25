namespace Inventory.Api.Observability;

/// <summary>Configuration section "Elasticsearch" in appsettings.json.</summary>
public sealed class ElasticsearchLoggingOptions
{
    public const string SectionName = "Elasticsearch";

    /// <summary>false = logs go to the console only.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>docker-compose.yml publishes Elasticsearch on this address.</summary>
    public string Url { get; set; } = "http://localhost:9200";

    /// <summary>
    /// Logs go to the data stream "logs-{Dataset}-{Namespace}", e.g. logs-microservices-dev.
    /// All three services share it; the field service.name tells them apart.
    /// The "logs-*-*" name pattern makes Elasticsearch apply its built-in logs template (ECS field mappings).
    /// </summary>
    public string Dataset { get; set; } = "microservices";

    public string Namespace { get; set; } = "dev";
}
