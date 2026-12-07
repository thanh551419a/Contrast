param(
    [string]$Prefix = "http://127.0.0.1:18924/",
    [string]$OutputJsonl = "y:\Contrast\My project\Sperush_Contrast\Contrast_Logging_Audit\evidence\runtime\mock_server_received.jsonl"
)

$ErrorActionPreference = "Stop"
$dir = Split-Path -Parent $OutputJsonl
if (-not (Test-Path $dir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
[System.IO.File]::WriteAllText($OutputJsonl, "", [System.Text.Encoding]::UTF8)

$listener = New-Object System.Net.HttpListener
$listener.Prefixes.Add($Prefix)
$listener.Start()

$seq = 0
$failNextCount = 0
$failNextCode = 500

function Send-Response {
    param(
        [System.Net.HttpListenerResponse]$Resp,
        [int]$StatusCode,
        [string]$Body
    )
    $Resp.StatusCode = $StatusCode
    $Resp.ContentType = "application/json; charset=utf-8"
    $bytes = [System.Text.Encoding]::UTF8.GetBytes($Body)
    $Resp.ContentLength64 = $bytes.Length
    $Resp.OutputStream.Write($bytes, 0, $bytes.Length)
    $Resp.OutputStream.Close()
}

try {
    while ($listener.IsListening) {
        $ctx = $listener.GetContext()
        $req = $ctx.Request
        $resp = $ctx.Response
        $path = $req.Url.AbsolutePath

        if ($req.HttpMethod -eq "GET" -and $path -eq "/health") {
            Send-Response $resp 200 ("{""ok"":true,""received"":" + $seq + "}")
            continue
        }

        if ($req.HttpMethod -eq "POST" -and $path -eq "/control/fault") {
            $nStr = $req.QueryString["fail_next"]
            $cStr = $req.QueryString["code"]
            if ($nStr) { $failNextCount = [int]$nStr } else { $failNextCount = 1 }
            if ($cStr) { $failNextCode = [int]$cStr } else { $failNextCode = 500 }
            Send-Response $resp 200 ("{""fault_armed"":true,""fail_next"":" + $failNextCount + ",""code"":" + $failNextCode + "}")
            continue
        }

        if ($req.HttpMethod -eq "POST" -and $path -eq "/control/shutdown") {
            Send-Response $resp 200 "{""shutting_down"":true}"
            break
        }

        $sr = New-Object System.IO.StreamReader($req.InputStream, [System.Text.Encoding]::UTF8)
        $bodyText = $sr.ReadToEnd()
        $sr.Dispose()

        $seq++
        $status = 200
        $mode = $req.QueryString["mode"]
        if ($mode -eq "fail400") {
            $status = 400
        } elseif ($failNextCount -gt 0) {
            $status = $failNextCode
            $failNextCount--
        }

        $record = [ordered]@{
            seq = $seq
            received_at_utc = [DateTime]::UtcNow.ToString("o")
            method = $req.HttpMethod
            raw_url = $req.RawUrl
            content_type = $req.ContentType
            status_code = $status
            body_bytes = [System.Text.Encoding]::UTF8.GetByteCount($bodyText)
            body_text = $bodyText
        } | ConvertTo-Json -Compress
        [System.IO.File]::AppendAllText($OutputJsonl, $record + "`n", [System.Text.Encoding]::UTF8)

        if ($status -ge 400) {
            Send-Response $resp $status ("{""status"":""error"",""code"":" + $status + ",""seq"":" + $seq + "}")
        } else {
            Send-Response $resp 200 ("{""status"":""ok"",""seq"":" + $seq + "}")
        }
    }
} finally {
    if ($listener.IsListening) { $listener.Stop() }
    $listener.Close()
}
