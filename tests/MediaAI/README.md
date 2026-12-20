# Media AI

Run `dotnet run --project tests/MediaAI/Smoke.csproj` from the solution root.
Production uses embedded ONNX models and CPU inference. No Python installation is required.

## Rebuilding the models

Use Python 3.11 with torch, numpy, pillow and onnx. Place the following inputs beside export.py.

- [classifier.pth](https://raw.githubusercontent.com/HuiZeng/Image-Adaptive-3DLUT/b491f6df64a588864739a157db271e5c848e1805/pretrained_models/sRGB/classifier.pth) and [LUTs.pth](https://raw.githubusercontent.com/HuiZeng/Image-Adaptive-3DLUT/b491f6df64a588864739a157db271e5c848e1805/pretrained_models/sRGB/LUTs.pth) from Hui Zeng et al., Image-Adaptive-3DLUT, Apache 2.0. The export fuses the tables with the classifier. C# handles bilinear resizing and trilinear interpolation.
- [general.pth](https://github.com/xinntao/Real-ESRGAN/releases/download/v0.2.5.0/realesr-general-x4v3.pth) from Xintao Wang et al., Real-ESRGAN, BSD 3-Clause. Export adds average pooling for 2x output and fixes input to 196 pixels including 34 pixels of context per side.

Run `py -3.11 tests/MediaAI/export.py` to regenerate both ONNX files under Models. Each model directory includes its upstream license.

## CPU comparison

Also download [x2.pth](https://github.com/xinntao/Real-ESRGAN/releases/download/v0.2.1/RealESRGAN_x2plus.pth) and [sample.png](https://raw.githubusercontent.com/pytorch/hub/master/images/dog.jpg) into this directory. Run `py -3.11 tests/MediaAI/compare.py`. This compares PyTorch on a single downsampled image with four threads. It excludes ONNX initialization, tiling overhead and file encoding.
