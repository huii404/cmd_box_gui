from pathlib import Path
from time import perf_counter
import sys
import torch
from PIL import Image
import numpy as np
sys.path.insert(0,str(Path(__file__).parent/'nafnet-src'))
from NAFNet_arch import NAFNet
root=Path(__file__).parent
weights=Path(sys.argv[1]) if len(sys.argv)>1 else Path('../../Models/NAFNet-SIDD-width32.pth')
weights=(root/'../../Models/NAFNet-SIDD-width32.pth').resolve() if len(sys.argv)==1 else weights.resolve()
torch.set_num_threads(4)
model=NAFNet(img_channel=3,width=32,middle_blk_num=12,enc_blk_nums=[2,2,4,8],dec_blk_nums=[2,2,2,2]).eval()
checkpoint=torch.load(weights,map_location='cpu',weights_only=True)
model.load_state_dict(checkpoint['params'])
sample=root/'sample.png'
if not sample.exists():
    sample=Path('../../tests/MediaAI/sample.png')
image=Image.open(sample).convert('RGB')
source=np.asarray(image,dtype=np.float32)/255.0
x=torch.from_numpy(source).permute(2,0,1).unsqueeze(0)
start=perf_counter()
with torch.inference_mode(): y=model(x).clamp(0,1)
print(f'NAFNet SIDD width32 CPU, 4 threads, {image.width}x{image.height}: {perf_counter()-start:.3f}s')
output=(y[0].permute(1,2,0).numpy()*255).round().astype(np.uint8)
Image.fromarray(output).save(root/'nafnet-denoised.png')
