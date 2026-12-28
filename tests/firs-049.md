# Forest rendering regression check (0.4.9)

The 0.4.9 game removed the old `InstanceBuffer.Buffer` member and split rendering into visible/shadow buffers and property blocks. On 0.4.7/0.4.8 the mod still swaps in its custom single-buffer snow shader. On 0.4.9 (or any version without a usable old buffer), it frosts the native material's base texture instead, leaving the native instancing path and shadow property blocks intact. This is intentionally a compatible fallback, not proof of identical visual snow coverage.

Use a disposable test profile/save on 0.4.9f5 with matching S1API and MelonLoader; do not use the main game installation. Compare identical camera positions and game time with winter off and on:

- Near trees, distant trees and billboard transitions remain visible, correctly positioned, and frosted. Walk and rotate the camera to reveal culling or LOD pop-in.
- Daylight tree shadow positions and silhouettes remain consistent with the trees, including off-camera or distant casters. Check that the added snow does not introduce floating or missing shadows.
- Disable winter in-game, reload if needed, and confirm the original textures/tints and normal rendering return. Enable again and confirm no duplicate frost or progressive tint change.
- Check the log for missing member errors, shader/buffer warnings, and the `firs: snow on ...` initialization summary.
- Repeat on 0.4.8f10 and 0.4.7f12 to confirm the previous custom shader and winter toggles still behave as before.

Build-only validation is not a substitute for these visual checks. Use `tests/touch.py` separately for the dedicated-server interaction regression (#54).
