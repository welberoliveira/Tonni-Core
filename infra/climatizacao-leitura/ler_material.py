import io
import json
import sys
from contextlib import closing
from pathlib import Path

MAX_TEXT = 120_000
MAX_PIXELS = 20_000_000
MAX_PAGES = 10
MAX_AUDIO_SAMPLES = 180 * 16_000


class MaterialError(Exception):
    pass


def texto_foto(image, engine):
    import numpy as np
    from PIL import ImageOps

    if image.width * image.height > MAX_PIXELS:
        raise MaterialError("Use uma imagem de até 20 megapixels.")
    image = ImageOps.exif_transpose(image).convert("RGB")
    image.thumbnail((2400, 2400))
    output = engine(np.array(image)[:, :, ::-1].copy(), use_cls=False)
    return "\n".join(output.txts or ())


def novo_leitor():
    from rapidocr import RapidOCR

    # Os modelos padrão de detecção e reconhecimento acompanham o pacote.
    package_models = Path(sys.modules["rapidocr"].__file__).parent / "models"
    det = package_models / "PP-OCRv6_det_small.onnx"
    rec = package_models / "PP-OCRv6_rec_small.onnx"
    if not det.is_file() or not rec.is_file():
        raise RuntimeError("Modelos locais de leitura indisponíveis")
    return RapidOCR(params={
        "Det.model_path": str(det), "Rec.model_path": str(rec),
        "Global.use_cls": False, "EngineConfig.onnxruntime.intra_op_num_threads": 2,
        "EngineConfig.onnxruntime.inter_op_num_threads": 1,
    })


def ler_foto(path):
    from PIL import Image, UnidentifiedImageError

    Image.MAX_IMAGE_PIXELS = MAX_PIXELS
    try:
        with Image.open(path) as image:
            return texto_foto(image, novo_leitor())
    except (UnidentifiedImageError, Image.DecompressionBombError, OSError) as error:
        raise MaterialError("Envie uma imagem legível em PNG, JPEG ou WebP.") from error


def ler_pdf(path):
    import pypdfium2 as pdfium

    try:
        with pdfium.PdfDocument(path if isinstance(path, bytes) else str(path)) as doc:
            if len(doc) > MAX_PAGES:
                raise MaterialError("Divida o PDF em arquivos de até 10 páginas.")
            engine = None
            pages = []
            for index in range(len(doc)):
                with closing(doc.get_page(index)) as page:
                    with closing(page.get_textpage()) as text_page:
                        text = text_page.get_text_bounded().strip()
                    if not text:
                        if engine is None:
                            engine = novo_leitor()
                        scale = min(2.5, 2400 / max(page.get_size()))
                        with closing(page.render(scale=scale)) as bitmap:
                            text = texto_foto(bitmap.to_pil(), engine)
                    pages.append(text)
            return "\n\n".join(pages)
    except pdfium.PdfiumError as error:
        raise MaterialError("Envie um PDF válido e sem senha.") from error


def ler_audio(path, model_path):
    import av
    import numpy as np
    from faster_whisper import WhisperModel

    formats = {".wav": "wav", ".mp3": "mp3", ".m4a": "mov", ".ogg": "ogg", ".webm": "matroska",
               ".flac": "flac", ".aac": "aac", ".mpeg": "mp3"}
    samples = []
    sample_count = 0
    resampler = av.AudioResampler(format="s16", layout="mono", rate=16_000)

    def append(frames):
        nonlocal sample_count
        for frame in frames:
            sample_count += frame.samples
            if sample_count > MAX_AUDIO_SAMPLES:
                raise MaterialError("Divida o áudio em arquivos de até 3 minutos.")
            samples.append(frame.to_ndarray().reshape(-1))

    try:
        with av.open(io.BytesIO(path.read_bytes()), format=formats[path.suffix],
                     options={"protocol_whitelist": "file,pipe"}) as container:
            if not container.streams.audio:
                raise MaterialError("O arquivo precisa conter uma faixa de áudio.")
            for frame in container.decode(audio=0):
                append(resampler.resample(frame))
            append(resampler.resample(None))
    except av.FFmpegError as error:
        raise MaterialError("Não foi possível ler este áudio. Envie outro arquivo.") from error

    if not samples:
        raise MaterialError("O arquivo não contém áudio audível.")
    waveform = np.concatenate(samples).astype(np.float32) / 32768.0
    whisper = WhisperModel(model_path, device="cpu", compute_type="int8", cpu_threads=2, local_files_only=True)
    segments, _ = whisper.transcribe(waveform, language="pt", beam_size=3, condition_on_previous_text=False)
    return " ".join(segment.text.strip() for segment in segments)


def main():
    mode, path, model_path = sys.argv[1:4]
    file = Path(path)
    try:
        if mode == "foto":
            text = ler_foto(file)
        elif mode == "pdf":
            text = ler_pdf(file)
        else:
            text = ler_audio(file, model_path)
        text = text.strip()
        if not text:
            raise MaterialError("Nenhum texto foi reconhecido. Confira o material ou digite os dados.")
        if len(text) > MAX_TEXT:
            raise MaterialError("O texto reconhecido é grande demais. Divida o material.")
        print(json.dumps({"texto": text}, ensure_ascii=False))
    except MaterialError as error:
        print(json.dumps({"erro": str(error)}, ensure_ascii=False))


if __name__ == "__main__":
    main()
