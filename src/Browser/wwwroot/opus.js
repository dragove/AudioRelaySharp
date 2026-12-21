// Loaded in the capture Worker and in the playback AudioWorklet. The module
// has no filesystem. These WASI stubs return EBADF for libc diagnostic output.
globalThis.RelayOpus = class RelayOpus {
    constructor(module, kbps, encode) {
        const closed = () => 8;
        this.api = new WebAssembly.Instance(module, {
            wasi_snapshot_preview1: { fd_write: closed, fd_seek: closed, fd_close: closed }
        }).exports;
        this.api._initialize();
        this.frames = this.api.setup(kbps, encode ? 1 : 0);
        if (this.frames !== (kbps === 10 ? 960 : 240)) throw new Error('Opus setup failed');
        this.samples = new Int16Array(this.api.memory.buffer, this.api.samples(), 2 * this.frames);
        this.bytes = new Uint8Array(this.api.memory.buffer, this.api.payload(), 960);
    }

    encode(frame) {
        if (frame.byteLength !== this.samples.byteLength + 4) throw new Error('Invalid input block');
        this.samples.set(new Int16Array(frame, 4));
        const n = this.api.compress_frame();
        if (n <= 0 || n > this.bytes.length) throw new Error('Opus encode failed');
        const packet = new Uint8Array(4 + n);
        packet.set(new Uint8Array(frame, 0, 4));
        packet.set(this.bytes.subarray(0, n), 4);
        return packet.buffer;
    }

    // Decode in playout order, once per sequence number. A missing packet
    // uses Opus loss concealment. Reuse the same view across render quanta.
    decode(packet) {
        if (packet) this.bytes.set(packet);
        if (this.api.decompress_frame(packet?.byteLength ?? 0) !== this.frames) this.samples.fill(0);
        return this.samples;
    }
};
