# ADOFAI Duet

Check: `dotnet run --project tests`

The shared check must run without game files. For the local plugin build use the exact Steam installation's Managed directory and compatible BepInEx core, as described in README.md. Keep game files, private paths, build output and local probes out of Git. Never send inputs or sound playback from the network receive path. Track real Steam tests separately from local simulations.