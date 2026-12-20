from pathlib import Path
import sys
root = Path(__file__).resolve().parent
sys.path.insert(0, str(root / 'deps'))
import torch
from torch import nn
def load(name):
    return torch.load(root / (name+'.pth'), map_location='cpu', weights_only=True)
class Adaptive(nn.Module):
    def __init__(self):
        super().__init__()
        layers = [nn.Identity()]
        for a,b in [(3,16),(16,32),(32,64),(64,128),(128,128)]:
            layers.extend([nn.Conv2d(a,b,3,2,1),nn.LeakyReLU(.2)])
            if a != 128:
                layers.append(nn.InstanceNorm2d(b,affine=True))
        self.model = nn.Sequential(*layers,nn.Dropout(),nn.Conv2d(128,3,8))
        self.load_state_dict(load('classifier'))
        lut = load('LUTs')
        self.register_buffer('tables',torch.stack([lut[str(i)]['LUT'] for i in range(3)]).reshape(3,-1))
    def forward(self,x):
        return self.model(x).reshape(1,3) @ self.tables
torch.onnx.export(Adaptive().eval(),torch.zeros(1,3,256,256),root.parents[1]/'Models/AdaptiveLUT/srgb.onnx',input_names=['rgb'],opset_version=17,dynamo=False)
class General(nn.Module):
    def __init__(self):
        super().__init__()
        layers=[]
        for i in range(33):
            layers.extend([nn.Conv2d(64 if i else 3,64,3,1,1),nn.PReLU(64)])
        self.body=nn.Sequential(*layers,nn.Conv2d(64,48,3,1,1))
        self.load_state_dict(load('general')['params'])
    def forward(self,x):
        y=nn.functional.pixel_shuffle(self.body(x),4)+nn.functional.interpolate(x,scale_factor=4)
        return nn.functional.avg_pool2d(y,2)
torch.onnx.export(General().eval(),torch.zeros(1,3,196,196),root.parents[1]/'Models/RealESRGAN/general.onnx',input_names=['rgb'],opset_version=17,dynamo=False)
