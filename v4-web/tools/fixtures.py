"""Generate synthetic data, or independently inspect downloaded PDFs with PyMuPDF."""
from pathlib import Path
from random import Random
import sys
import pymupdf as pdf
from PIL import Image, ImageChops, ImageStat

qa = Path('qa')
qa.mkdir(exist_ok=True)
if 'verify' not in sys.argv:
    rng = Random(413)
    img = Image.frombytes('RGB', (1320, 830), rng.randbytes(1320*830*3))
    img.save(qa / 'test.jpg', quality=95)
    with pdf.open() as doc:
        for i in range(36):
            w, h = (600, 400) if i % 2 else (430, 720)
            page = doc.new_page(width=w, height=h)
            page.insert_text((75, 83), f'PaperDesk batch {i+1:02}', fontsize=15)
            page.draw_rect((35, 90, 280, 211), fill=(.22, .41, .92))
            if i == 1:
                page.insert_image((40, 214, 290, 376), filename=str(qa / 'test.jpg'))
            if i == 2:
                page.set_rotation(90)
        doc.save(qa / '36.pdf')
        doc.save(qa / 'pass.pdf', encryption=pdf.PDF_ENCRYPT_AES_256,
                 user_pw='test', owner_pw='test')
    # Non-square quadrants make accidental mirrors and double rotation obvious.
    corners = Image.new('RGB', (800, 500))
    for i, rgb in enumerate(((240, 15, 15), (15, 220, 15), (15, 15, 235), (230, 212, 12))):
        x, y = (i % 2) * 400, (i // 2) * 250
        corners.paste(rgb, (x, y, x + 400, y + 250))
    corners.save(qa / 'corners.png')
    with pdf.open() as doc:
        for angle in (0, 90):
            p = doc.new_page(width=860, height=560)
            p.insert_image((30, 30, 830, 530), filename=str(qa / 'corners.png'))
            p.set_cropbox((30, 30, 830, 530))
            p.set_rotation(angle)
        doc.save(qa / 'corners.pdf', deflate=True)
    with pdf.open() as doc:
        scan = img.convert('L')
        scan.save(qa / 'gray.jpg', quality=96)
        p = doc.new_page(width=396, height=249)
        xref = p.insert_image(p.rect, filename=str(qa / 'gray.jpg'))
        # PyMuPDF may wrap a gray JPEG in an ICC profile. Test the plain
        # DeviceGray path separately from the profiled RGB conversion path.
        doc.xref_set_key(xref, 'ColorSpace', '/DeviceGray')
        p.insert_text((30, 90), 'Searchable grayscale test', fontsize=16)
        doc.save(qa / 'gray.pdf')
    print('Generated synthetic 36 page documents, photo, rotation, gray and password fixtures')
else:
    for variant in ['desktop', 'phone']:
        for mode, n in [('extract',2),('compress',3)]:
            with pdf.open(qa / f'{variant}-{mode}.pdf') as doc:
                assert len(doc) == n
                for p in doc:
                    assert abs(p.rect.width-595.28) < 1, p.rect
                    assert abs(p.rect.height-841.89) < 1, p.rect
                    assert p.get_images()
    with pdf.open(qa / 'assembled.pdf') as doc:
        assert len(doc) == 5
        for i, id_ in enumerate([1, 36, 3, 2, None]):
            p = doc[i]
            print(i+1, p.rect, p.get_text().strip())
            if id_ is not None:
                assert f'batch {id_:02}' in p.get_text()
            w, h = (841.89, 595.28) if i in (1, 2, 4) else (595.28, 841.89)
            assert abs(p.rect.width-w) < 1 and abs(p.rect.height-h) < 1, p.rect
        snap = Image.open(qa / 'preview.png').convert('RGB')
        pix = doc[4].get_pixmap()
        saved = Image.frombytes('RGB', (pix.width,pix.height),pix.samples)
        size = (108, 76)
        err = ImageStat.Stat(ImageChops.difference(snap.resize(size), saved.resize(size))).mean
        assert max(err) < 10, err
        print('Preview vs saved mean abs RGB error', err)
    with pdf.open(qa / 'quick.pdf') as doc:
        assert len(doc)==36
        assert doc[0].rect.width==430 and doc[0].rect.height==720
        assert doc[2].rect.width==720
        assert all(f'batch {i+1:02}' in p.get_text() for i,p in enumerate(doc))
        assert (qa / 'quick.pdf').stat().st_size < (qa / '36.pdf').stat().st_size
        print('Quick compression', (qa / '36.pdf').stat().st_size, (qa / 'quick.pdf').stat().st_size)
    expected_colors = [(240,15,15),(15,15,235),(230,212,12),(15,220,15)]
    for mode in ('desktop', 'phone'):
        with pdf.open(qa / f'rotated-crops-{mode}.pdf') as doc:
            assert len(doc) == 12
            for i, page in enumerate(doc):
                turn = (i % 4 + (i // 4 == 2)) % 4
                w, h = (500,800) if turn % 2 else (800,500)
                if i < 4:
                    assert abs(page.rect.width / page.rect.height - (297/210 if w>h else 210/297)) < .001
                else:
                    assert abs(page.rect.width/w-.4)<.015 and abs(page.rect.height/h-.4)<.015, (i,page.rect)
                pix = page.get_pixmap()
                for dx,dy in ((.18,.18),(.82,.18),(.18,.82),(.82,.82),(.5,.5)):
                    rgb = pix.pixel(int(pix.width*dx),int(pix.height*dy))
                    assert max(abs(a-b) for a,b in zip(rgb,expected_colors[turn]))<6, (mode,i,rgb,turn)
        print(mode,'12 cropped pages match the selected quadrant')
    with pdf.open(qa / 'gray-small.pdf') as doc:
        assert doc[0].get_images()[0][5]=='DeviceGray'
        assert 'Searchable grayscale' in doc[0].get_text()
        assert (qa/'gray-small.pdf').stat().st_size < (qa/'gray.pdf').stat().st_size
    print('PDF verification passed')
