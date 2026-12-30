import sharp from 'sharp';

// Result cards show many photos at once, so they get them as WebP: the same number of pixels as the API's JPEG in about
// half the bytes. Converted photos are kept in memory only, and handed out only after the API has answered for the
// photo again, so a removed ad's photos go as soon as before (FR-WEB-03).

/** At this quality the difference from the JPEG cannot be seen on a card. */
const QUALITY = 70;

/** Keeps the photos used last, up to a number of bytes. A photo never changes under its ID. */
export class PhotoMemory {
  private readonly photos = new Map<string, Buffer>();
  private bytes = 0;

  constructor(private readonly maxBytes = 16 * 1024 * 1024) {}

  get(id: string): Buffer | undefined {
    const photo = this.photos.get(id);
    if (photo) {
      this.photos.delete(id);
      this.photos.set(id, photo);
    }

    return photo;
  }

  set(id: string, photo: Buffer): void {
    this.bytes += photo.length - (this.photos.get(id)?.length ?? 0);
    this.photos.delete(id);
    this.photos.set(id, photo);
    for (const [oldest, { length }] of this.photos) {
      if (this.bytes <= this.maxBytes) {
        break;
      }

      this.photos.delete(oldest);
      this.bytes -= length;
    }
  }
}

const memory = new PhotoMemory();
const running = new Map<string, Promise<Buffer | null>>();

/** The photo as WebP, or null when that fails or saves nothing (then the JPEG is sent). */
export async function cardPhoto(id: string, jpeg: Buffer): Promise<Buffer | null> {
  const known = memory.get(id) ?? running.get(id);
  if (known) {
    return known;
  }

  const work = sharp(jpeg)
    .webp({ quality: QUALITY })
    .toBuffer()
    .then(
      (webp) => {
        if (webp.length >= jpeg.length) {
          return null;
        }

        memory.set(id, webp);
        return webp;
      },
      () => null,
    )
    .finally(() => running.delete(id));
  running.set(id, work);
  return work;
}
