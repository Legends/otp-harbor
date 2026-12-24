"""Generate deterministic derivatives only from reviewed genuine app captures."""
import argparse, hashlib, json, shutil, subprocess, sys
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont
from screenshot_cleanup import clean_android, clean_desktop, DESKTOP_CORNER_RADIUS
from marketing_environment import require_pinned_dependencies
import windows_store_campaign
ROOT=Path(__file__).resolve().parents[2]/'artifacts/marketing'
parser=argparse.ArgumentParser()
parser.add_argument('--platform',choices=('all','desktop','android'),default='all')
parser.add_argument('--windows-store-only', action='store_true')
parser.add_argument('--captures', type=Path)
parser.add_argument('--source-commit')
args=parser.parse_args()
if (args.captures or args.source_commit) and not args.windows_store_only:
    parser.error('Capture import is available with --windows-store-only.')
require_pinned_dependencies()
source=ROOT/'source'; manifest_path=ROOT/'manifest.json'
manifest=json.loads(manifest_path.read_text(encoding='utf-8'))
if args.windows_store_only:
    windows_store_campaign.generate(ROOT, manifest, args.source_commit, args.captures)
    manifest_path.write_text(json.dumps(manifest, indent=2) + '\n', encoding='utf-8')
    count = sum(len(items) for items in manifest['storeCampaignOrder'].values())
    print(f'Generated {count} localized Windows Store images.')
    sys.exit(0)
previous_generated=manifest.get('generated',[])
selected=('desktop','android') if args.platform=='all' else (args.platform,)
def belongs_to_selected(entry):
    path=entry['path']
    if Path(path).parent == windows_store_campaign.MANDARIN_ROOT:
        return False
    return path=='website/gallery.json' or any(path==f'composites/{platform}/light-dark-account-list.png'
        or path.startswith(f'website/optimized/{platform}/')
        or (platform=='desktop' and path.startswith('store/windows/'))
        or (platform=='android' and path.startswith('store/android/'))
        for platform in selected)
generated=[entry for entry in previous_generated if not belongs_to_selected(entry)]
publishable_screens={'account-list','settings','account-context-menu','account-editor','search','appearance','backup','imports','icon-management','security','create-group','delete-swipe','edit-swipe'}
rejected_captures={('android','light','delete-swipe'),('android','light','edit-swipe')}
store_screens={'account-list','settings','account-context-menu','search','appearance','backup','imports','icon-management','security'}
def digest(path):
    if path.suffix.lower()=='.json':
        text=path.read_text(encoding='utf-8').replace('\r\n','\n').replace('\r','\n')
        return hashlib.sha256(text.encode('utf-8')).hexdigest()
    return hashlib.sha256(path.read_bytes()).hexdigest()
def record(path, kind, parents=(), platform=None):
    relative=path.relative_to(ROOT).as_posix()
    entry={'path':relative,'sha256':digest(path),'kind':kind}
    if platform: entry['platform']=platform
    if parents: entry['sourceSha256']=[digest(p) for p in parents]
    return entry
for platform in selected:
    for theme in ('light','dark'):
        folder=source/platform/theme
        images=sorted(folder.glob('*.png')) if folder.exists() else []
        if not images: raise SystemExit(f'Missing {platform} {theme} captures')
        for path in images:
            image=Image.open(path); image.verify()
            if path.stem not in publishable_screens or (platform,theme,path.stem) in rejected_captures:
                continue
            output_name=path.name
            destination=ROOT/'website/optimized'/platform/theme/output_name
            destination.parent.mkdir(parents=True,exist_ok=True)
            with Image.open(path) as image:
                cleaned,crop=clean_android(image) if platform=='android' else clean_desktop(image)
                cleaned.save(destination,optimize=True)
            web_entry=record(destination,'cleaned-website-capture',[path],platform)
            web_entry['sourcePath']=path.relative_to(ROOT).as_posix()
            web_entry['sourceCrop']=list(crop)
            if platform=='desktop': web_entry['cornerMaskRadius']=DESKTOP_CORNER_RADIUS
            generated.append(web_entry)
            if platform=='desktop' and path.stem in store_screens:
                with Image.open(destination) as image:
                    app_pixels=image.convert('RGBA')
                    width,height=app_pixels.size
                    genuine=False  # A cleaned, masked capture is a documented derivative.
                    if not genuine:
                        frame_width=max(1366,width+160)
                        frame_height=max(frame_width+34,height+120)
                        background='#e8eef7' if theme=='light' else '#071121'
                        framed=Image.new('RGB',(frame_width,frame_height),background)
                        position=((frame_width-width)//2,(frame_height-height)//2)
                        framed.paste(app_pixels,position,app_pixels)
                store=ROOT/'store/windows/screenshots'/theme/path.name
                store.parent.mkdir(parents=True,exist_ok=True)
                if genuine:
                    shutil.copyfile(path,store)
                else:
                    framed.save(store,optimize=True)
                if store.stat().st_size>50_000_000: raise SystemExit(f'Store image exceeds 50MB: {store}')
                entry=record(store,'genuine-store-screenshot' if genuine else 'framed-store-screenshot-candidate',[path],platform)
                if not genuine:
                    entry['nativeAppBounds']=[*position,width,height]
                    entry['sourceCrop']=list(crop)
                    entry['cornerMaskRadius']=DESKTOP_CORNER_RADIUS
                    entry['publicationUse']='Store screenshot candidate: cleaned app pixels on neutral frame; manual review required'
                generated.append(entry)
    left=source/platform/'light'/'account-list.png'
    right=source/platform/'dark'/'account-list.png'
    if not left.exists() or not right.exists():
        print(f'Skipping {platform} comparison until both account-list captures exist')
    else:
        with Image.open(left) as original_light, Image.open(right) as original_dark:
            light=clean_android(original_light)[0] if platform=='android' else clean_desktop(original_light)[0]
            dark=clean_android(original_dark)[0] if platform=='android' else clean_desktop(original_dark)[0]
            if light.size!=dark.size: raise SystemExit(f'{platform} Light/Dark account lists differ in size')
            gap=32; pad=48; label=60
            width=light.width*2+gap+pad*2; height=light.height+pad*2+label
            canvas=Image.new('RGB',(width,height),'#101C31')
            canvas.paste(light,(pad,pad+label),light if light.mode=='RGBA' else None)
            canvas.paste(dark,(pad+light.width+gap,pad+label),dark if dark.mode=='RGBA' else None)
            draw=ImageDraw.Draw(canvas)
            # Pillow's bundled default font is used; no external font assets.
            font=ImageFont.load_default(size=34)
            draw.text((pad,pad),'Light Theme',fill='#FFFFFF',font=font)
            draw.text((pad+light.width+gap,pad),'Dark Theme',fill='#FFFFFF',font=font)
            target=ROOT/'composites'/platform/'light-dark-account-list.png'
            target.parent.mkdir(parents=True,exist_ok=True)
            canvas.save(target,optimize=True)
            generated.append(record(target,'designed-comparison',[left,right],platform))
if 'desktop' in selected:
    app_icon=ROOT.parents[1]/'OtpHarbor.UI.Avalonia.Desktop/Assets/Icons/app-1024.png'
    with Image.open(app_icon) as original:
        if original.width<300 or original.height<300 or original.width!=original.height:
            raise SystemExit(f'App icon master must be square and at least 300 pixels: {app_icon}')
        tile=original.convert('RGBA').resize((300,300),Image.Resampling.LANCZOS)
    tile_path=ROOT/'store/windows/icons/otp-harbor-tile-300.png'
    tile_path.parent.mkdir(parents=True,exist_ok=True)
    tile.save(tile_path,optimize=True)
    entry=record(tile_path,'store-app-tile-icon',[app_icon],'desktop')
    entry['sourcePath']=app_icon.relative_to(ROOT.parents[1]).as_posix()
    generated.append(entry)

manifest['generated']=sorted(generated,key=lambda entry:entry['path'])
current_paths={entry['path'] for entry in generated}
for entry in previous_generated:
    if belongs_to_selected(entry) and entry['path'] not in current_paths and entry['path']!='website/gallery.json':
        stale=(ROOT/entry['path']).resolve()
        if not stale.is_relative_to(ROOT.resolve()):
            raise ValueError(f'Stale marketing asset escaped its root: {stale}')
        if stale.is_file(): stale.unlink()
store_priority={
    'light/account-list.png':(1,'Main account list — Light theme'),
    'dark/account-list.png':(2,'Main account list — Dark theme'),
    'light/settings.png':(3,'Appearance settings — Light theme'),
    'dark/settings.png':(4,'Appearance settings — Dark theme'),
    'dark/account-context-menu.png':(5,'Account actions and QR options'),
    'dark/imports.png':(6,'Account import formats — Dark theme'),
    'light/imports.png':(7,'Account import formats — Light theme'),
    'light/search.png':(8,'Find an account'),
    'light/account-editor.png':(9,'Add and edit accounts'),
    'light/backup.png':(10,'Encrypted backup and restore'),
}
store_entries=[entry for entry in generated if entry['kind'] in ('genuine-store-screenshot','framed-store-screenshot-candidate')]
store_entries.sort(key=lambda entry:store_priority.get(
    entry['path'].removeprefix('store/windows/screenshots/'),(99,entry['path']))[0])
available_store_paths={entry['path'] for entry in store_entries}
manifest['storeRecommendedOrder']=[{
    'path':f'store/windows/screenshots/{relative}',
    'caption':caption,
    'status':'ready for manual review' if f'store/windows/screenshots/{relative}' in available_store_paths else 'awaiting eligible genuine capture',
} for relative,(_,caption) in sorted(store_priority.items(),key=lambda item:item[1][0])]
manifest['storeUploadOrder']=[{
    'path':entry['path'],
    'caption':store_priority.get(
        entry['path'].removeprefix('store/windows/screenshots/'),
        (99,'OTP Harbor for Windows'))[1]
    } for entry in store_entries[:10]]
if 'desktop' in selected:
    windows_store_campaign.generate(ROOT, manifest)
manifest['publicationStatus']='review required: inspect every image, legal names and app state before publication'
manifest_path.write_text(json.dumps(manifest,indent=2)+'\n',encoding='utf-8')
print(f'Generated {len(generated)} derivatives from genuine app captures.')
subprocess.run([sys.executable, str(Path(__file__).with_name('Generate-WebsiteShowcase.py')), '--platform', args.platform], check=True)
