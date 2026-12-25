using System.Text.Json;

namespace Inventory.Infrastructure.Messaging;

internal static class MessagingJson
{
    /// <summary>camelCase JSON, the usual convention for messages shared between services.</summary>
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
}
