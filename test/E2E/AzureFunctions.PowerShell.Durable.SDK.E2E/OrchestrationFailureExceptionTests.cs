// Copyright (c) .NET Foundation. All rights reserved.
// Licensed under the MIT License. See License.txt in the project root for full license information.

using System.Collections;
using System.Management.Automation;
using DurableEngine;
using DurableEngine.Actions;
using DurableEngine.Models;
using Microsoft.PowerShell.Commands;
using Newtonsoft.Json.Linq;
using Xunit;

namespace AzureFunctions.PowerShell.Durable.SDK.E2E
{
    public class OrchestrationFailureExceptionTests
    {
        private const string SampleJson = """{"Customer":{"Id":"1001","Settings":[{"key":"a","value":"b"}]}}""";
        private const string FailureMessage = "The real failure reason";

        [Fact]
        public void FormatsFailureWithPSCustomObjectActivityInput()
        {
            object psCustomObject = JsonObject.ConvertFromJson(SampleJson, error: out _);
            var actions = SingleActionList(new CallActivityAction("MyActivity", psCustomObject));

            var exception = new OrchestrationFailureException(actions, customStatus: null, new Exception(FailureMessage));
            JObject payload = ExtractPayload(exception, FailureMessage);

            Assert.False((bool)payload["IsDone"]!);
            Assert.Equal(JTokenType.Null, payload["Output"]!.Type);
            Assert.Equal(FailureMessage, (string)payload["Error"]!);
            Assert.Equal(JTokenType.Null, payload["CustomStatus"]!.Type);
            Assert.Equal(1, (int)payload["SchemaVersion"]!);

            JObject action = Assert.IsType<JObject>(payload["Actions"]![0]![0]);
            Assert.Equal("MyActivity", (string)action["FunctionName"]!);
            Assert.Equal((int)ActionType.CallActivity, (int)action["ActionType"]!);
            Assert.Equal("1001", (string)action["Input"]!["Customer"]!["Id"]!);
            Assert.Equal("a", (string)action["Input"]!["Customer"]!["Settings"]![0]!["key"]!);
            Assert.Equal("b", (string)action["Input"]!["Customer"]!["Settings"]![0]!["value"]!);
        }

        [Fact]
        public void FormatsFailureWithHashtableHoldingPSCustomObjectAndWrappedScalar()
        {
            var psCustomObject = (PSObject)JsonObject.ConvertFromJson(SampleJson, error: out _);
            object customer = psCustomObject.Properties["Customer"].Value;
            object wrappedString = PSObject.AsPSObject("1001");

            var input = new Hashtable
            {
                ["Customer"] = customer,
                ["Id"] = wrappedString,
            };
            var actions = SingleActionList(new CallActivityAction("MyActivity", input));

            var exception = new OrchestrationFailureException(actions, customStatus: null, new Exception(FailureMessage));
            JObject payload = ExtractPayload(exception, FailureMessage);

            JToken serializedInput = payload["Actions"]![0]![0]!["Input"]!;
            Assert.Equal("1001", (string)serializedInput["Id"]!);
            Assert.Equal("1001", (string)serializedInput["Customer"]!["Id"]!);
            Assert.Equal("b", (string)serializedInput["Customer"]!["Settings"]![0]!["value"]!);
        }

        [Fact]
        public void FormatsFailureWithPSCustomObjectAndWrappedScalarCustomStatus()
        {
            object customStatusObject = JsonObject.ConvertFromJson(SampleJson, error: out _);
            var actions = new List<List<OrchestrationAction>> { new List<OrchestrationAction>() };

            var objException = new OrchestrationFailureException(actions, customStatusObject, new Exception(FailureMessage));
            JObject objPayload = ExtractPayload(objException, FailureMessage);

            Assert.Equal("1001", (string)objPayload["CustomStatus"]!["Customer"]!["Id"]!);
            Assert.Equal("a", (string)objPayload["CustomStatus"]!["Customer"]!["Settings"]![0]!["key"]!);

            object wrappedStatus = PSObject.AsPSObject("step-failed");
            var scalarException = new OrchestrationFailureException(actions, wrappedStatus, new Exception(FailureMessage));
            JObject scalarPayload = ExtractPayload(scalarException, FailureMessage);

            Assert.Equal("step-failed", (string)scalarPayload["CustomStatus"]!);
        }

        [Fact]
        public void FormatsFailureAcrossActionTypesWithPSObjects()
        {
            object psCustomObject = JsonObject.ConvertFromJson(SampleJson, error: out _);
            var retryPolicy = new RetryPolicy(
                maxNumberOfAttempts: 3,
                firstRetryInterval: TimeSpan.FromSeconds(30),
                backoffCoefficient: 2.0,
                maxRetryInterval: null,
                retryTimeout: null);
            var fireAt = new DateTime(2026, 8, 5, 12, 0, 0, DateTimeKind.Utc);

            var callActivity = new CallActivityAction("Act1", psCustomObject);
            var actions = new List<List<OrchestrationAction>>
            {
                new List<OrchestrationAction>
                {
                    new CallActivityWithRetryAction("ActRetry", psCustomObject, retryPolicy),
                    new CallSubOrchestratorAction("Sub1", psCustomObject, "sub-id", "1.0"),
                    new CallSubOrchestratorWithRetryAction("SubRetry", PSObject.AsPSObject("1001"), "sub-id-2", retryPolicy, "2.0"),
                    new CreateDurableTimerAction(fireAt),
                    new ExternalEventAction("Approval"),
                    new WhenAllAction(new OrchestrationAction[] { callActivity }),
                    new WhenAnyAction(new OrchestrationAction[] { callActivity }),
                }
            };

            var exception = new OrchestrationFailureException(actions, psCustomObject, new Exception(FailureMessage));
            JObject payload = ExtractPayload(exception, FailureMessage);

            JArray serializedActions = Assert.IsType<JArray>(payload["Actions"]![0]);
            Assert.Equal(7, serializedActions.Count);
            Assert.Equal(30000, (int)serializedActions[0]["RetryOptions"]!["firstRetryIntervalInMilliseconds"]!);
            Assert.Equal("1001", (string)serializedActions[0]["Input"]!["Customer"]!["Id"]!);
            Assert.Equal("sub-id", (string)serializedActions[1]["InstanceId"]!);
            Assert.Equal("1001", (string)serializedActions[2]["Input"]!);
            Assert.Equal(fireAt, ((DateTime)serializedActions[3]["FireAt"]!).ToUniversalTime());
            Assert.Equal("Approval", (string)serializedActions[4]["ExternalEventName"]!);
            Assert.Equal("Act1", (string)serializedActions[5]["CompoundActions"]![0]!["FunctionName"]!);
            Assert.Equal((int)ActionType.WhenAny, (int)serializedActions[6]["ActionType"]!);
        }

        private static List<List<OrchestrationAction>> SingleActionList(OrchestrationAction action)
        {
            return new List<List<OrchestrationAction>>
            {
                new List<OrchestrationAction> { action }
            };
        }

        private static JObject ExtractPayload(OrchestrationFailureException exception, string expectedMessage)
        {
            Assert.StartsWith(expectedMessage + OrchestrationFailureException.OutOfProcDataLabel, exception.Message);
            int markerIndex = exception.Message.IndexOf(OrchestrationFailureException.OutOfProcDataLabel, StringComparison.Ordinal);
            string json = exception.Message[(markerIndex + OrchestrationFailureException.OutOfProcDataLabel.Length)..];
            return JObject.Parse(json);
        }
    }
}
