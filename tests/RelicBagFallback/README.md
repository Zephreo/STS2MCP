# Multiplayer relic fallback export

Build and run against the mainline or public beta game assemblies using
`dotnet run --project STS2MCP/tests/RelicBagFallback -c Release -p:STS2GameDataDir=...`.
The harness invokes the compiled mod against an actual game `RelicGrabBag` and
`Player`. It checks empty, missing, and unreadable fallback queue exports
and verifies that exporting the shared bag leaves the treasure RNG counter unchanged.
