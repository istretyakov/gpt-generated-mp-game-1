$root = Split-Path -Parent $PSScriptRoot
Set-Location "$root\server"
$env:CGO_ENABLED = "0"
go build -trimpath -ldflags "-s -w" -o gameserver.exe ./cmd/gameserver
