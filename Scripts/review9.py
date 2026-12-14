from pathlib import Path
from PIL import Image
import json
base=Path('Screenshots/Pack9')
rows=json.loads((base/'results.json').read_text())
sheet=Image.new('RGB',(1200,len(rows)*135))
for i,row in enumerate(rows):
    slug=row['slug']
    for j,k in enumerate(['Flat','Hills','Mountains']):
        for d in range(5):
            with Image.open(base/slug/f'{k}-{d}.png') as img:
                assert img.size==(1920,1080)
                sheet.paste(img.resize((80,45)),((5*j+d)*80,i*135))
    with Image.open('Thumbnails/'+slug+'.png') as img:
        assert img.size==(1024,1024)
        sheet.paste(img.resize((90,90)),(0,i*135+45))
    with Image.open(base/slug/'Mountains-2.png') as img:
        sheet.paste(img.resize((160,90)),(95,i*135+45))
    with Image.open(base/slug/'Flat-2.png') as img:
        sheet.paste(img.resize((160,90)),(260,i*135+45))
    print(slug,round(row['fps'],2),row['material']['AlbedoWidth'])
sheet.save('Cache/Pack9/review.jpg',quality=94)
