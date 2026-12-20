from pathlib import Path
from time import perf_counter
from PIL import Image
import numpy as np
import torch
import torch.nn.functional as f
root = Path(__file__).resolve().parent
torch.set_num_threads(4)
def conv(x,k):
    return f.conv2d(x,w[k+'.weight'],w[k+'.bias'],padding=1)
def general(x):
    y=x
    for i in range(0,66,2):
        y=f.prelu(conv(y,'body.'+str(i)),w[f'body.{i+1}.weight'])
    y=f.pixel_shuffle(conv(y,'body.66'),4)+f.interpolate(x,scale_factor=4)
    return f.avg_pool2d(y,2)
def x2(x):
    start=conv(f.pixel_unshuffle(x,2),'conv_first')
    y=start
    for i in range(23):
        skip=y
        for j in range(1,4):
            features=[y]
            for k in range(1,6):
                z=conv(torch.cat(features,1),f'body.{i}.rdb{j}.conv{k}')
                if k<5: features.append(f.leaky_relu(z,.2))
            y=y+.2*z
        y=skip+.2*y
    y=start+conv(y,'conv_body')
    for i in (1,2):
        y=f.leaky_relu(conv(f.interpolate(y,scale_factor=2),f'conv_up{i}'),.2)
    return conv(f.leaky_relu(conv(y,'conv_hr'),.2),'conv_last')
im=Image.open(root/'sample.png').convert('RGB').resize((384,384))
ref=torch.from_numpy(np.array(im)).permute(2,0,1)[None].float()/255
x=f.interpolate(ref,scale_factor=.5,mode='bicubic',antialias=True).clamp(0,1)
for fn in (general,x2):
    d=torch.load(root/(fn.__name__+'.pth'),map_location='cpu',weights_only=True)
    w=d.get('params_ema',d.get('params'))
    t=perf_counter()
    out=fn(x).clamp(0,1)
    print(fn.__name__,perf_counter()-t,'seconds',-10*torch.log10((out-ref).square().mean()).item(),'dB')
    Image.fromarray((out[0].permute(1,2,0)*255).round().byte().numpy()).save(root/(fn.__name__+'.png'))
