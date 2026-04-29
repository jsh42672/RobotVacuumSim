// Decal Liquid Setup
//
// This comparison system uses URP Decal Projector for the wet-floor layer.
// If puddle decals are not visible, check the active URP Renderer Asset:
//
// 1. Open Project Settings > Graphics.
// 2. Select the URP Renderer Asset used by the active URP Asset.
// 3. Click Add Renderer Feature > Decal.
// 4. Set Technique to DBuffer.
//    DBuffer is required when the decal must override MAOS/Smoothness.
// 5. In the active URP Asset, enable Opaque Texture.
//    The transparent surface layer samples Scene Color, so refraction will
//    look flat or incorrect if Opaque Texture is disabled.
// 6. For the most visible water highlight, also confirm:
//    - HDR is enabled on the URP Asset.
//    - Main Light rendering is Per Pixel, not disabled.
//    - A Directional Light exists in the scene and points at the floor.
//
// This file is intentionally comment-only. It documents the required manual
// renderer setup without modifying the project's renderer asset by script.
