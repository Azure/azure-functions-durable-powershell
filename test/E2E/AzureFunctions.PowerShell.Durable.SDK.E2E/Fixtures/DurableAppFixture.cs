// Copyright (c) .NET Foundation. All rights reserved.
// Licensed under the MIT License. See License.txt in the project root for license information.

namespace AzureFunctions.PowerShell.Durable.SDK.Tests.E2E
{
    using System;
    using System.Diagnostics;
    using Xunit;
    using Xunit.Abstractions;
    using Xunit.Sdk;
    
    public class DurableAppFixture : IDisposable
    {
        private IMessageSink _diagnosticMessageSink;
        private bool _disposed;
        private Process? _funcProcess;

        public DurableAppFixture(IMessageSink diagnosticMessageSink)
        {
            _diagnosticMessageSink = diagnosticMessageSink;
            bool useExternalHost = ValidateConfiguration(
                Environment.GetEnvironmentVariable(
                    "AzureFunctionsJobHost__extensions__durableTask__httpSettings__excludeManagementKeyFromUrls"),
                Environment.GetEnvironmentVariable("E2E_TEST_DURABLE_SYSTEM_KEY"),
                Environment.GetEnvironmentVariable("FunctionAppUrl"));

            if (useExternalHost)
            {
                WriteDiagnosticMessage("Using the configured external Functions host.");
                return;
            }
            // Kill any existing func processes
            WriteDiagnosticMessage("Shutting down any running Functions hosts.");
            FixtureHelpers.KillExistingFuncProcesses();

            // Start func processes
            WriteDiagnosticMessage("Starting Functions hosts.");
            _funcProcess = FixtureHelpers.GetFuncProcess();

            FixtureHelpers.StartProcessWithLogging(_funcProcess);
            Thread.Sleep(TimeSpan.FromSeconds(30));
        }

        internal static bool ValidateConfiguration(
            string? excludeManagementKeyFromUrls,
            string? durableSystemKey,
            string? functionAppUrl)
        {
            bool excludeKey = bool.TryParse(excludeManagementKeyFromUrls, out bool parsedExclude) && parsedExclude;
            bool hasExternalHost = !string.IsNullOrEmpty(functionAppUrl);

            if (hasExternalHost)
            {
                if (!Uri.TryCreate(functionAppUrl, UriKind.Absolute, out var host)
                    || (host.Scheme != Uri.UriSchemeHttp && host.Scheme != Uri.UriSchemeHttps))
                {
                    throw new InvalidOperationException("FunctionAppUrl must be an absolute HTTP or HTTPS URL.");
                }
            }

            if (excludeKey)
            {
                if (!hasExternalHost)
                {
                    throw new InvalidOperationException(
                        "FunctionAppUrl must be set to an external Functions host when " +
                        "AzureFunctionsJobHost__extensions__durableTask__httpSettings__excludeManagementKeyFromUrls " +
                        "is enabled. The bundled Microsoft.Azure.WebJobs.Extensions.DurableTask 3.10.0 package in " +
                        "test/E2E/durableApp/extensions.csproj does not support httpSettings.excludeManagementKeyFromUrls.");
                }

                if (string.IsNullOrWhiteSpace(durableSystemKey))
                {
                    throw new InvalidOperationException(
                        "E2E_TEST_DURABLE_SYSTEM_KEY is required when management URL key exclusion is enabled.");
                }
            }

            return hasExternalHost;
        }

        public void Dispose()
        {
            if (!_disposed)
            {
                WriteDiagnosticMessage("DurableAppFixture disposing.");
                if (_funcProcess != null)
                {
                    WriteDiagnosticMessage($"Shutting down Functions host for {Constants.DurableAppCollectionName}");
                    _funcProcess.Kill();
                    _funcProcess.Dispose();
                }
            }
            _disposed = true;
        }

        private bool WriteDiagnosticMessage(string message)
        {
            return _diagnosticMessageSink.OnMessage(new DiagnosticMessage(message));
        }

        [CollectionDefinition(Constants.DurableAppCollectionName)]
        public class DurableAppCollection : ICollectionFixture<DurableAppFixture>
        {
            // This class has no code, and is never created. Its purpose is simply
            // to be the place to apply [CollectionDefinition] and all the
            // ICollectionFixture<> interfaces.
        }
    }
}