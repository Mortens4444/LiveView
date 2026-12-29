const headerEnd = [13, 10, 13, 10];

/**
 * Cuts the images (JPEG, or WebP or PNG from an agent) out of the stream of GET /api/live/cameras/{id}/stream: every part has a Content-Length.
 * An <img> cannot be used for it, because it cannot send the login token.
 */
export class MjpegParser {
    #buffer = new Uint8Array(256 * 1024);
    #count = 0;

    /** Adds the received bytes, returns the images (Blob) that became complete. */
    push(chunk) {
        if (this.#count + chunk.length > this.#buffer.length) {
            const larger = new Uint8Array(Math.max(this.#buffer.length * 2, this.#count + chunk.length));
            larger.set(this.#buffer.subarray(0, this.#count));
            this.#buffer = larger;
        }

        this.#buffer.set(chunk, this.#count);
        this.#count += chunk.length;

        const images = [];
        let position = 0;
        for (;;) {
            const bodyStart = this.#findBody(position);
            if (bodyStart < 0) {
                break;
            }

            const header = String.fromCharCode(...this.#buffer.subarray(position, bodyStart));
            const length = Number(/content-length:\s*(\d+)/i.exec(header)?.[1]);
            if (!length) {
                throw new Error('A part of the stream has no Content-Length.');
            }

            if (bodyStart + length > this.#count) {
                break;
            }

            const type = /content-type:\s*(\S+)/i.exec(header)?.[1] ?? 'image/jpeg';
            images.push(new Blob([this.#buffer.slice(bodyStart, bodyStart + length)], { type }));
            position = bodyStart + length;
        }

        this.#buffer.copyWithin(0, position, this.#count);
        this.#count -= position;
        return images;
    }

    #findBody(from) {
        for (let i = from; i + headerEnd.length <= this.#count; i++) {
            if (headerEnd.every((value, offset) => this.#buffer[i + offset] === value)) {
                return i + headerEnd.length;
            }
        }

        return -1;
    }
}
