// This worker and the rendering worklet exchange audio directly. Drawing the WASM canvas
// must never hold up inbound packets or batch microphone frames on the UI thread.
let ws, channel, audio, live = false, direct = false, lastPing, timer, compressed, encoder;
let sendLimit, maxBatch, batchTime = 0, lastFrame = 0, batchBytes = 0, batchPackets = 0;
function signal(data) {
    if (ws?.readyState === 1) ws.send(data);
}
function receive(frame) {
    if (live && frame instanceof ArrayBuffer &&
        (compressed ? frame.byteLength > 4 && frame.byteLength <= 964 : frame.byteLength === 964))
        audio.postMessage(frame, [frame]);
}
function send({data}) {
    if (!live) return;
    if (encoder) data = encoder.encode(data);
    else if (compressed || data.byteLength !== 964) return;
    const dc = direct ? channel : ws;
    if (dc.readyState !== 'open' && dc.readyState !== 1) return;
    // Some drivers run 16 render quanta together. A 2048-frame callback
    // delivers 8–9 packets before the transport can report a drained queue.
    // Discount just-submitted bytes within a batch, for at most 12 ms.
    const now = performance.now();
    if (dc.bufferedAmount === 0 || now - lastFrame >= 5 || now - batchTime >= 12) {
        batchTime = now;
        batchBytes = batchPackets = 0;
    }
    lastFrame = now;
    if (dc.bufferedAmount - batchBytes >= sendLimit || batchPackets >= maxBatch) return;
    dc.send(data);
    batchBytes += data.byteLength;
    batchPackets++;
}
function open({mode, port, kbps, codec}) {
    compressed = !!codec;
    // Opus frame sizes vary dramatically with silence. A queue of one loud
    // frame should not exhaust the budget for the first quiet frame.
    const period = kbps === 10 ? 20 : 5;
    maxBatch = 120 / period;
    sendLimit = Math.max(2, Math.floor(30 / period)) * (4 + Math.ceil((kbps ?? 1536) * period / 8));
    if (compressed && mode !== 'listen') {
        importScripts('/opus.js');
        encoder = new RelayOpus(codec, kbps, true);
    }
    audio = port;
    audio.onmessage = send;
    ws = new WebSocket('wss://' + location.host + '/listen');
    ws.binaryType = 'arraybuffer';
    ws.onopen = () => signal(compressed ? mode + ' ' + kbps : mode);
    ws.onmessage = ({data}) => {
        if (typeof data === 'string') {
            if (data.startsWith('start ')) {
                direct = data === 'start rtc';
                live = true;
                if (!direct) timer = setInterval(() => {
                    lastPing = performance.now();
                    signal(new Int32Array([-1]));
                }, 1500);
            }
            postMessage({message:data});
        } else if (data.byteLength === 4 && lastPing != null && !direct) {
            signal(new Int32Array([Math.round(performance.now() - lastPing)]));
            lastPing = null;
        } else if (!direct) receive(data);
    };
    ws.onclose = () => postMessage({closed:true});
}
self.onmessage = ({data}) => {
    if (data.mode) open(data);
    if (data.send != null) signal(data.send);
    if (data.channel) {
        channel = data.channel;
        channel.binaryType = 'arraybuffer';
        channel.onmessage = e => { if (direct) receive(e.data); };
        channel.onclose = () => { if (direct) postMessage({closed:true}); };
        channel.onopen = () => postMessage({open:true});
        if (channel.readyState === 'open') postMessage({open:true});
    }
    if (data.close) {
        live = false;
        clearInterval(timer);
        audio?.close();
        channel?.close();
        ws?.close();
        close();
    }
};
