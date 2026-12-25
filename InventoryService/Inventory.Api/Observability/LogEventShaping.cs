using System.Text;
using Elastic.CommonSchema;
using Elastic.CommonSchema.Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Parsing;

namespace Inventory.Api.Observability;

/// <summary>
/// Small tweaks so the documents in Elasticsearch are easy to search in Kibana.
/// </summary>
public static class LogEventShaping
{
    /// <summary>
    /// The ECS formatter writes text properties to "labels.*" (exact-match keyword fields) but other types,
    /// such as Guid, to "metadata.*". This enricher turns every Guid into text, so all ids end up together:
    /// labels.CorrelationId, labels.OrderId, labels.MessageId, labels.EventType.
    /// </summary>
    public sealed class GuidsAsText : ILogEventEnricher
    {
        public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
        {
            foreach (var (name, value) in logEvent.Properties.ToArray())
            {
                if (value is ScalarValue { Value: Guid guid })
                    logEvent.AddOrUpdateProperty(new LogEventProperty(name, new ScalarValue(guid.ToString())));
            }
        }
    }

    /// <summary>Sets service.name / service.environment and writes the message without quotes around text values.</summary>
    public static LogEventEcsDocument Shape(LogEventEcsDocument document, LogEvent logEvent, string serviceName, string environment)
    {
        document.Service ??= new Service();
        document.Service.Name = serviceName;
        document.Service.Environment = environment;
        document.Message = RenderWithoutQuotes(logEvent);
        return document;
    }

    /// <summary>Serilog's default rendering is: HTTP "POST" "/orders" responded 201. This gives: HTTP POST /orders responded 201.</summary>
    private static string RenderWithoutQuotes(LogEvent logEvent)
    {
        var output = new StringBuilder();
        using var writer = new StringWriter(output);
        foreach (var token in logEvent.MessageTemplate.Tokens)
        {
            if (token is PropertyToken property
                && logEvent.Properties.TryGetValue(property.PropertyName, out var value)
                && value is ScalarValue { Value: string text })
            {
                writer.Write(text);
            }
            else
            {
                token.Render(logEvent.Properties, writer);
            }
        }
        writer.Flush();
        return output.ToString();
    }
}
