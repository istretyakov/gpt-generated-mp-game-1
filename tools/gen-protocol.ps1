$root = Split-Path -Parent $PSScriptRoot
Set-Location $root
go run ./proto/gen -schema proto/schema -go server/internal/protocol -cs unity/Assets/Game.Protocol/Generated
