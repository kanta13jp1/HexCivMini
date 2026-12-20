# HexCiv Mini: 10-Turn Siege

A lightweight Unity WebGL tactical hex-siege mini-game derived from [HexCiv](https://my-web-app-b67f4.web.app/shop/hexciv?utm_source=github&utm_campaign=hexciv_mini_launch).

## Play Now (Free Browser WebGL — v0.3)
- **Play directly in browser**: https://kanta13jp1.github.io/HexCivMini/
- **Releases**: https://github.com/kanta13jp1/HexCivMini/releases/tag/v0.3
- **Full Windows 64-bit 4X edition (`HexCiv`)**: https://my-web-app-b67f4.web.app/shop/hexciv?utm_source=github&utm_campaign=hexciv_mini_launch

## Features
- 5 handcrafted hex siege stages (`River Crossing`, `Twin Citadels`, `Siege of Uruk`, `Iron Pass`, and **`Sun Bastion`** added in `v0.3`)
- **Tactical Move Undo** (`UNDO (Z)` button or `Z` key) for non-combat player moves (cleared automatically on attack, citadel capture, or turn end)
- Live hover **combat forecast** (`DMG`, `DEF` bonus, `CTR`, `[KO!]`) via pure `PreviewCombat`, terrain hover readout, `Tab` ready-unit cycling, and `1`–`5` stage quick-launch keys
- 3 unit classes (`Sword`, `Archer`, `Cavalry`) with terrain defense (`Forest`, `Hill`, `Citadel`) and counter-attacks
- Deterministic AI opponent, procedural 3D hex & unit meshes, synthesized WebGL-safe audio, and zero external asset dependencies
- Direct funnel link to the full Windows 64-bit edition (`HexCiv`)

## Build & Test (Unity 2022.3.29f1)
- Run core unit tests (`18/18`):
  `Unity.exe -batchmode -quit -nographics -projectPath . -executeMethod HexCivMiniBuilder.RunCoreTests`
- Build optimized WebGL:
  `Unity.exe -batchmode -quit -nographics -projectPath . -buildTarget WebGL -executeMethod HexCivMiniBuilder.PerformWebGLBuild`
