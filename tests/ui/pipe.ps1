# Sends one JSON line to the engine's pipe and prints the reply line.
param(
    [Parameter(Mandatory)][string]$Line,
    [int]$TimeoutMs = 5000,
    [string]$Pipe = 'sahar'
)
$ErrorActionPreference = 'Stop'
$enc = [System.Text.UTF8Encoding]::new($false)
# A connection the server drops before anything is sent («Stream was not readable», CI run 48638000596) is retried:
# nothing reached the engine yet, so a second try cannot run a command twice.
for ($try = 1; ; $try++) {
    $client = [System.IO.Pipes.NamedPipeClientStream]::new('.', $Pipe, [System.IO.Pipes.PipeDirection]::InOut)
    try {
        $client.Connect($TimeoutMs)
        $writer = [System.IO.StreamWriter]::new($client, $enc)
        $reader = [System.IO.StreamReader]::new($client, $enc)
        break
    }
    catch [System.ArgumentException] { $client.Dispose(); if ($try -ge 3) { throw }; Start-Sleep -Milliseconds 200 }
    catch { $client.Dispose(); throw }
}
try {
    $writer.NewLine = "`n"
    $writer.AutoFlush = $true
    $writer.WriteLine($Line)
    $reader.ReadLine()
}
finally {
    $client.Dispose()
}
