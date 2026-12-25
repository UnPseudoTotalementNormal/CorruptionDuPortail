import sys
from PIL import Image
out,cols,w=sys.argv[1],int(sys.argv[2]),int(sys.argv[3]); fs=sys.argv[4:]
ims=[Image.open(f).convert('RGB') for f in fs]; ims=[i.resize((w,i.height*w//i.width),Image.LANCZOS) for i in ims]
h=ims[0].height; rows=-(-len(ims)//cols); s=Image.new('RGB',(w*cols+4*(cols-1),h*rows+4*(rows-1)),(90,90,90))
for k,i in enumerate(ims): s.paste(i,((k%cols)*(w+4),(k//cols)*(h+4)))
s.save(out,quality=90)
