# Source Layout

- `BotLink/` - Discord/bot account linking and bot HTTP API calls.
- `Core/` - plugin entrypoint, shared models, and player lookup helpers.
- `Creative/` - creative-mode inventory and command-zone behavior.
- `Network/` - shared RPC names, RPC wiring, and send-state helpers.
- `Pyre/` - admin `pyre_burn` command that burns the building pieces in a circle, from the top down by default (event finale).
- `Patches/` - general Valheim patches that do not yet belong to a narrower feature area.
- `Siege/` - siege portal bridge and related test command.
- `ShipPassword/` - server-validated ship helm password setup and control access.
- `Telemetry/Common/` - shared telemetry serialization, math, and runtime metadata.
- `Telemetry/FrameMetrics/` - local frame-time measurement.
- `Telemetry/RpcTrace/` - local storage, RPC probes, and socket metrics.

Keep new feature code in the narrowest folder that describes the behavior. Add a new top-level feature folder when a feature has multiple files or is expected to grow.
