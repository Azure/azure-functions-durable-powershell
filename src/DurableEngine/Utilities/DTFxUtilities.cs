using Microsoft.DurableTask;
using Microsoft.PowerShell.Commands;
using System;
using System.Collections.Generic;

namespace DurableEngine.Utilities
{
    internal class DTFxUtilities
    {
        internal static string SerializeToJson(object value)
        {
            if (value == null)
            {
                return null;
            }

            // JsonObject is used here rather than JsonConvert because of a shared dependency with the PowerShell worker,
            // and because PowerShell types such as PSCustomObject and PSObject-wrapped values fail under Newtonsoft.Json.
            // If the PowerShell worker ever changes the JSON serializer, then this repository would need to align with that.
            var context = new JsonObject.ConvertToJsonContext(
                maxDepth: 100,
                enumsAsStrings: false,
                compressOutput: true);

            return JsonObject.ConvertToJson(value, context);
        }

        /// <summary>
        /// DataConverter class needed to instantiate a DTFx orchestrator executor.
        /// </summary>
        internal class JsonDataConverter : DataConverter
        {
            internal JsonDataConverter()
            {
            }

            /// <inheritdoc/>
            public override string Serialize(object value)
            {
                return SerializeToJson(value);
            }

            /// <inheritdoc/>
            public override object Deserialize(string data, Type targetType)
            {
                return data != null ? JsonObject.ConvertFromJson(data, error: out _) : null;
            }
        }

        /// <summary>
        /// Represents a DTFx orchestrator state.
        /// </summary>
        internal sealed class OrchestratorState
        {
            internal string InstanceId { get; set; }

            internal IList<DurableTask.Core.History.HistoryEvent> PastEvents { get; set; }

            internal IList<DurableTask.Core.History.HistoryEvent> NewEvents { get; set; }

            internal int? UpperSchemaVersion { get; set; }
        }

    }
}