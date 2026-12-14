"""Restore package.zip files from the repository's CC0 distribution."""
from pathlib import Path
import hashlib,json
for p in Path('Metadata').glob('pack9_*.json'):
    item=json.loads(p.read_text('utf8'))
    dest=Path(item['packageRelativePath'])
    if not dest.exists():
        parts=sorted(dest.parent.glob('package.part*'))
        data=b''.join(part.read_bytes() for part in parts)
        if hashlib.sha256(data).hexdigest()!=item['defaultPhysicalValues']['SHA256']:
            raise ValueError(str(dest))
        dest.write_bytes(data)
    if hashlib.sha256(dest.read_bytes()).hexdigest()!=item['defaultPhysicalValues']['SHA256']:
        raise ValueError(str(dest))
