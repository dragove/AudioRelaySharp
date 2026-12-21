// Opus packets remain encoded until they reach the head of the reorder queue.
// Output and microphone capture always run at 48 kHz.
const slots = 64; // 40 packets for a 200 ms buffer plus reorder headroom
class RelayPCM extends AudioWorkletProcessor {
    constructor(options) {
        super();
        const {mode, codec, kbps, bufferMs, deviceFrames = 0} = options.processorOptions;
        this.tx = mode !== 'listen';
        this.rx = mode !== 'mic';
        this.decoder = this.rx && codec ? new RelayOpus(codec, kbps, false) : null;
        this.period = codec && kbps === 10 ? 20 : 5;
        this.frames = 48 * this.period;
        this.deviceHint = Math.min(24, Math.ceil(deviceFrames / this.frames));
        this.minimum = this.period === 20 ? 2 : 1;
        this.decoded = -1;
        this.block = null;
        this.txSeq = 0;
        this.offset = 0;
        this.peak = 0;
        this.report = 0;
        this.input = new Int16Array(2 + this.frames * 2);
        this.slots = new Array(slots).fill(null);
        this.next = -1;
        this.last = -1;
        this.pos = 0;
        this.ready = false;
        this.prefetch = false;
        this.initialWait = 0;
        this.arrivals = this.groupFrames = this.groups = this.previousGroup = this.burstAge = 0;
        this.burst = this.recentBurst = 1;
        this.reserve = 0;
        this.target = this.adaptive = Math.max(this.minimum, 20 / this.period);
        this.manual = false;
        this.stable = 0;
        this.skew = 0;
        this.left = this.right = 0;
        this.ids = new Float64Array(slots).fill(-1);
        this.setBuffer(bufferMs ?? 10);
        this.port.onmessage = ({data}) => {
            if ('bufferMs' in data) {
                this.setBuffer(data.bufferMs);
                return;
            }
            this.audio = data.port;
            this.audio.onmessage = e => this.receive(e.data);
        };
    }
    setBuffer(ms) {
        if (!Number.isInteger(ms) || ms < 0 || ms > 200 || ms % 5 !== 0) return;
        this.manual = ms !== 0;
        const before = this.playoutTarget();
        this.target = ms ? Math.max(this.minimum, Math.ceil(ms / this.period)) : this.adaptive;
        const after = this.playoutTarget();
        if (after > before) this.ready = false;
        if (after < before && this.next >= 0 && this.last - this.next + 1 > after) {
            this.next = this.last - after + 1;
            this.pos = 0;
        }
        this.stable = this.skew = 0;
        this.prefetch = false;
    }
    playoutTarget() {
        return this.burst > 1 ? Math.max(this.target, this.burst + 1 + this.reserve) : this.target;
    }
    observeArrivals(size) {
        // A large sender callback can deliver many 5 ms packets at once.
        // Keep their duration in reserve after three similar groups. Ignore
        // a one-off backlog, and forget the floor if the sender changes.
        this.groupFrames += size;
        // Retain the last full second as well as this partial second.
        // Alternating 8–9 packet batches must not reset to a one-packet
        // floor merely because a single 10-packet peak has expired.
        if ((this.burstAge += size) >= 48000) {
            this.burst = this.recentBurst;
            this.recentBurst = 1;
            this.burstAge -= 48000;
            if (this.burst === 1) this.reserve = 0;
        }
        const n = this.arrivals;
        this.arrivals = 0;
        // A pair delivered before the very first render can be exhausted
        // entirely by a single callback. Wait once for the next delivery,
        // with a 20 ms limit for isolated sounds at the end of a stream.
        if (this.decoded < 0 && n === 2 && this.period === 5 && this.target === 2)
            this.initialWait = 4 * this.frames;
        if (n < 2 || n > 25) return;
        // The capture callback can be larger than this device's output
        // block. A first delivery of up to 4096 frames also needs headroom.
        if (this.decoded < 0 && this.deviceHint > 0 && n <= Math.ceil(4096 / this.frames))
            this.burst = Math.max(this.burst, n);
        if (this.groupFrames > (4 * this.previousGroup + 4) * this.frames ||
            Math.abs(n - this.previousGroup) > Math.max(1, this.previousGroup / 3)) this.groups = 0;
        if (++this.groups >= 3) {
            this.recentBurst = Math.max(this.recentBurst, n, this.previousGroup);
            this.burst = Math.max(this.burst, this.recentBurst);
            this.groups = 3;
        }
        this.groupFrames = 0;
        this.previousGroup = n;
    }
    receive(data) {
        if (!this.rx || data.byteLength <= 4 || data.byteLength > 964 ||
            (!this.decoder && data.byteLength !== 964)) return;
        const id = new DataView(data).getUint32(0,true);
        if (this.ids[id%slots] === id) return;
        if (id < this.next) {
            // The first packet delivered on an unordered DataChannel need
            // not be the first one sent. Never rewind after playback starts.
            if (this.decoded >= 0 || this.last - id >= slots) return;
            this.next = id;
        }
        if (this.next < 0 || id-this.next >= slots) {
            // baseLatency is a provisional hint for the first second only.
            // Actual packet arrivals determine the floor thereafter.
            if (this.next < 0 && this.deviceHint > 1) {
                this.burst = this.deviceHint;
                this.burstAge = 0;
            }
            this.next=id;
            this.ready=this.prefetch=false;
            this.pos=0;
            this.slots.fill(null);
            this.ids.fill(-1);
        }
        this.last=Math.max(this.last,id);
        this.arrivals++;
        this.slots[id%slots]=this.decoder ? new Uint8Array(data,4) : new Int16Array(data,4);
        this.ids[id%slots]=id;
    }
    process(inputs,outputs) {
        const input=inputs[0][0], out=outputs[0], size=out[0].length;
        if (this.rx) this.observeArrivals(size);
        const target = this.playoutTarget();
        let ahead=this.last-this.next+1;
        if (ahead > target + Math.max(Math.ceil(25/this.period), this.burst + 2)) {
            this.next = this.last-target+1;
            this.pos=0;
            ahead=target;
            this.skew=0;
        }
        if (this.initialWait > 0)
            this.initialWait = ahead === 2 && target === 2 ? Math.max(0, this.initialWait - size) : 0;
        if (!this.ready && this.next >= 0 && ahead >= target && !this.initialWait) {
            // A 240-frame packet runs out 16 frames before the end of the
            // second 128-frame render. Give a one-packet queue a single
            // render quantum of headroom without waiting for a second packet.
            if (target === 1 && ahead === 1 && !this.prefetch) this.prefetch = true;
            else {
                this.prefetch = false;
                this.ready = true;
                this.skew = 0;
            }
        }
        // Smooth clock correction across render quanta. Interpolate across packet
        // boundaries too, avoiding periodic whole-sample insertions or drops.
        const center = Math.max(target - 0.5, 0.5 + size / this.frames);
        if (this.ready) this.skew += (ahead - this.pos/this.frames - center - this.skew)*0.008;
        const step=1+Math.max(-0.002,Math.min(0.002,this.skew*0.00065));
        for (let i=0;i<size;i++) {
            if (this.tx && input && this.audio) {
                const v=Math.max(-1,Math.min(1,input[i]));
                this.peak=Math.max(this.peak,Math.abs(v));
                this.input[2+this.offset*2]=this.input[3+this.offset*2]=v*32767;
                if (++this.offset===this.frames) {
                    new DataView(this.input.buffer).setUint32(0,this.txSeq++,true);
                    this.audio.postMessage(this.input.buffer,[this.input.buffer]);
                    this.input=new Int16Array(2 + this.frames * 2);
                    this.offset=0;
                }
            }
            if (!this.ready) continue;
            if (this.decoded !== this.next) {
                this.decoded=this.next;
                const slot=this.next%slots;
                const data=this.ids[slot]===this.next ? this.slots[slot] : null;
                this.block=this.decoder ? this.decoder.decode(data) : data;
            }
            const block=this.block;
            if (block) {
                const k=Math.floor(this.pos), j=k*2, f=this.pos-k;
                const l=k===0?this.left:block[j-2];
                const r=k===0?this.right:block[j-1];
                out[0][i]=(l+f*(block[j]-l))/32768;
                out[1][i]=(r+f*(block[j+1]-r))/32768;
                this.peak=Math.max(this.peak,Math.abs(out[0][i]),Math.abs(out[1][i]));
            }
            this.pos+=step;
            if (this.pos>=this.frames) {
                this.left=block?block[block.length-2]:0;
                this.right=block?block[block.length-1]:0;
                this.pos-=this.frames;
                this.slots[this.next++%slots]=null;
                if (this.next>this.last) {
                    this.ready=false;
                    if (this.burst > 1) this.reserve = Math.min(this.reserve + 1, 2);
                    if (!this.manual) this.target=this.adaptive=Math.min(60/this.period,this.target+1);
                    this.stable=0;
                } else if (++this.stable*this.period>=10000) {
                    if (this.reserve > 0) this.reserve--;
                    if (!this.manual) this.target=this.adaptive=Math.max(this.minimum,Math.ceil(15/this.period),this.target-1);
                    this.stable=0;
                }
            }
        }
        if ((this.report+=size)>=1200) {
            this.report-=1200;
            this.port.postMessage(this.peak);
            // Keep short transients visible between display refreshes. This
            // envelope is for metering only and never changes the samples.
            this.peak=this.peak < .0005 ? 0 : this.peak * .8;
        }
        return true;
    }
}
registerProcessor('relay-pcm',RelayPCM);
