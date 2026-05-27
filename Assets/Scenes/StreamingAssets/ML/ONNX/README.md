Place your trained YOLO ONNX files in this folder.

Recommended setup for this project:
- Unity 6 Sentis package: `com.unity.sentis@2.1.2`
- Input source: `Robot View.renderTexture`
- Preferred model families: YOLOv8 / YOLOv10 exported to ONNX

Suggested workflow:
1. Copy the trained `.onnx` file into this folder.
2. Let Unity import it as a `ModelAsset`.
3. Create a `RobotViewYoloSentisConfig` asset.
4. Assign the imported `ModelAsset` and labels file.
5. Attach `RobotViewYoloSentisDetector` to a scene object and connect `RobotDownCameraController`.
