import path from 'node:path';
import sharp, { type OverlayOptions } from 'sharp';
import { LOGO_BACK_HOME, LOGO_CREAM, LOGO_FRONT_HOME, LOGO_GOLD } from './logo';
import { escapeXml } from './sitemap-xml';

// The picture social media shows for a shared link: 1200 x 630 pixels, as JPEG (some apps skip pictures over a few
// hundred kilobytes). Text is drawn with our own font by Pango, which joins Myanmar letters correctly; the server
// needs no installed fonts.

export const PREVIEW_WIDTH = 1200;
export const PREVIEW_HEIGHT = 630;

const FONT = path.join(process.cwd(), 'assets/fonts/NotoSansMyanmar.ttf');
const TEAL = '#0F5E63';
const YELLOW = '#F2C14E';
/** The two homes of the app icon; they take the part from 166,166 to 856,852 of their square. */
const HOMES = `<path fill="${LOGO_GOLD}" fill-rule="evenodd" d="${LOGO_BACK_HOME}"/><path fill="${LOGO_CREAM}" fill-rule="evenodd" d="${LOGO_FRONT_HOME}"/>`;
const MARGIN = 60;

/** Lets a few tasks run at once and a few more wait; the others are turned away. */
export class Places {
  private running = 0;
  private readonly waiting: (() => void)[] = [];

  constructor(
    private readonly atOnce: number,
    private readonly maxWaiting: number,
  ) {}

  get full(): boolean {
    return this.running >= this.atOnce && this.waiting.length >= this.maxWaiting;
  }

  /** The task's result; null, without starting it, when all places are taken. */
  async run<T>(task: () => Promise<T>): Promise<T | null> {
    if (this.full) {
      return null;
    }

    if (this.running < this.atOnce) {
      this.running++;
    } else {
      await new Promise<void>((resolve) => this.waiting.push(resolve)); // takes over the place of the one that ends
    }

    try {
      return await task();
    } finally {
      const next = this.waiting.shift();
      if (next) {
        next();
      } else {
        this.running--;
      }
    }
  }
}

/** Drawing keeps a processor busy: one at a time per copy of the website, whoever asks, so pages stay quick (T-115). */
export const previewPlaces = new Places(1, 20);

export interface PreviewCard {
  brand: string;
  /** Large, e.g. the price; `detail` follows it in smaller letters. */
  headline: string;
  detail?: string;
  line?: string | null;
  photo?: Buffer | null;
}

const span = (text: string, size: number, colour: string) => `<span size="${size}pt" foreground="${colour}">${escapeXml(text)}</span>`;

/** One line of text as a picture, made narrower when it does not fit. */
async function textLine(markup: string, weight: string, maxWidth: number): Promise<{ data: Buffer; width: number; height: number }> {
  const drawn = await sharp({ text: { text: markup, font: `Noto Sans Myanmar ${weight}`, fontfile: FONT, rgba: true, dpi: 72 } })
    .png()
    .toBuffer({ resolveWithObject: true });
  if (drawn.info.width <= maxWidth) {
    return { data: drawn.data, width: drawn.info.width, height: drawn.info.height };
  }

  const smaller = await sharp(drawn.data).resize({ width: maxWidth }).png().toBuffer({ resolveWithObject: true });
  return { data: smaller.data, width: smaller.info.width, height: smaller.info.height };
}

export async function drawPreview(card: PreviewCard): Promise<Buffer> {
  const width = PREVIEW_WIDTH - 2 * MARGIN;
  const headline = await textLine(`${span(card.headline, 78, '#FFFFFF')}${card.detail ? span(`   ${card.detail}`, 38, '#FFFFFF') : ''}`, 'Bold', width);
  const line = card.line ? await textLine(span(card.line, 40, YELLOW), 'Bold', width) : null;
  const brand = await textLine(span(card.brand, 34, '#FFFFFF'), 'Bold', 400);

  const lineTop = PREVIEW_HEIGHT - 50 - (line?.height ?? 0);
  const headlineTop = lineTop - (line ? 26 : 0) - headline.height;
  const shade = Math.max(0, headlineTop - 130);
  const badge = 84 + brand.width + 28;
  const shapes = `<svg xmlns="http://www.w3.org/2000/svg" width="${PREVIEW_WIDTH}" height="${PREVIEW_HEIGHT}">
<defs><linearGradient id="g" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#06292B" stop-opacity="0"/><stop offset="0.42" stop-color="#06292B" stop-opacity="0.8"/><stop offset="1" stop-color="#06292B" stop-opacity="0.94"/></linearGradient></defs>
${
  card.photo
    ? `<rect y="${shade}" width="${PREVIEW_WIDTH}" height="${PREVIEW_HEIGHT - shade}" fill="url(#g)"/>`
    : `<svg x="790" y="50" width="340" height="340" viewBox="146 144 730 730">${HOMES}</svg>`
}
<rect x="${MARGIN - 20}" y="40" width="${badge}" height="80" rx="18" fill="${TEAL}"/>
<svg x="${MARGIN - 8}" y="48" width="64" height="64" viewBox="96 94 830 830">${HOMES}</svg>
</svg>`;

  const layers: OverlayOptions[] = [
    { input: Buffer.from(shapes) },
    { input: brand.data, left: MARGIN + 64, top: Math.round(80 - brand.height / 2) },
    { input: headline.data, left: MARGIN, top: headlineTop },
  ];
  if (line) {
    layers.push({ input: line.data, left: MARGIN, top: lineTop });
  }

  const background = card.photo
    ? sharp(card.photo).resize(PREVIEW_WIDTH, PREVIEW_HEIGHT, { fit: 'cover' }).flatten({ background: TEAL })
    : sharp({ create: { width: PREVIEW_WIDTH, height: PREVIEW_HEIGHT, channels: 3, background: TEAL } });
  return background.composite(layers).jpeg({ quality: 80, mozjpeg: true }).toBuffer();
}
