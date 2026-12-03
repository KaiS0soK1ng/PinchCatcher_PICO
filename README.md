# PinchCatcher PICO

A Unity/PICO XR research prototype for gaze and pinch target selection. It includes four interaction techniques: SemiDwell, SemiSwipe, SemiTilt, and SemiNDH.

## Setup

- Unity editor: 2021.3.28f1c1
- Platform: Android on a PICO headset with eye and hand tracking enabled
- Open `Assets/Scenes/SampleScene.unity` after Unity resolves the packages.

The PICO XR integration package is referenced as a local dependency in `Packages/manifest.json`. Download/install the compatible PICO Unity Integration SDK and place its package folder next to this project as `PICO Unity Integration SDK-3.4.0-20260226`, or update the package path for your own machine. The SDK itself is not included in this repository.

For project details and usage, see [使用说明.md](使用说明.md) and [四种选择方式说明.md](四种选择方式说明.md).
