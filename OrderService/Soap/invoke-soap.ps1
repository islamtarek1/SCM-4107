param(
    [string]$Endpoint = "http://localhost:5149/soap/availability",
    [string]$ResourceId = "4107-R1"
)

$request = Get-Content -Raw (Join-Path $PSScriptRoot "availability-request.xml")
$request = $request.Replace("<inv:ResourceId>4107-R1</inv:ResourceId>", "<inv:ResourceId>$ResourceId</inv:ResourceId>")

Invoke-WebRequest `
    -Uri $Endpoint `
    -Method Post `
    -ContentType "text/xml; charset=utf-8" `
    -Headers @{ SOAPAction = '"urn:scm-4107:inventory:GetAvailability"' } `
    -Body $request
