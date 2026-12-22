# Runtime Target Assessment

StreamDecky targets `net11.0-windows`. The launcher targets `net11.0` and is
published with NativeAOT.

## Support window

| Release | Track | End of support |
|---------|-------|----------------|
| .NET 10 | LTS | November 14, 2028 |
| .NET 11 | STS | November 14, 2028 |

STS releases are supported for 24 months, so both releases end on the same day
and .NET 10 offers no longer support window than .NET 11. Dates are from
Microsoft's [support policy](https://dotnet.microsoft.com/platform/support/policy/dotnet-core).

## Requirements on the user's computer

- Releases are self-contained, so users do not install a runtime.
- .NET 11 needs an x64 processor with the `x86-64-v2` instruction set (SSE4.2 and
  POPCNT). Windows 11 has the same requirement, and so does every processor
  Microsoft supports for Windows 10. StreamDecky does not start on older ones.
- ReadyToRun code is compiled for `x86-64-v3` (AVX2). Processors without it still
  run StreamDecky, with a slower start.

## Changing the target

Treat a target-framework change as a separate release decision:

- Read Microsoft's [list of breaking changes](https://learn.microsoft.com/dotnet/core/compatibility/breaking-changes)
  for the new version.
- Run the full test suite and a candidate build (`build.yml`).
- Try the candidate by hand: signing, tray icon, overlay, input simulation,
  startup with Windows, and an update from the previous release.
