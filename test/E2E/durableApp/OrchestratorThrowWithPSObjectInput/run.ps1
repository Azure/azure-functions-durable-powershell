param($Context)

$ErrorActionPreference = 'Stop'

$null = Invoke-DurableActivity -FunctionName 'Hello' -Input $Context.Input
$wrappedScalar = @{ Id = ('1001' | ForEach-Object { $_ }) }
$null = Invoke-DurableActivity -FunctionName 'Hello' -Input $wrappedScalar
Set-DurableCustomStatus -CustomStatus $Context.Input

throw 'The real failure reason'
