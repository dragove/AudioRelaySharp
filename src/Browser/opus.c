// One fixed-memory instance per worker. Allocate the codec once before starting
// the graph. No calls into JavaScript during compression or playout.
#include <stddef.h>
#include <stdint.h>
#include <opus.h>

static OpusEncoder *encoder;
static OpusDecoder *decoder;
static int frames;
static int16_t pcm[960 * 2];
static unsigned char packet[960];

int16_t *samples(void) { return pcm; }
unsigned char *payload(void) { return packet; }

int setup(int kbps, int encode)
{
    if (encoder || decoder || kbps < 10 || kbps > 450) return -1;
    const int voice = kbps == 10;
    frames = voice ? 960 : 240;
    int err;
    if (encode) {
        encoder = opus_encoder_create(48000, 2, voice ? OPUS_APPLICATION_VOIP :
                                      OPUS_APPLICATION_RESTRICTED_LOWDELAY, &err);
        if (!encoder || err != OPUS_OK ||
            opus_encoder_ctl(encoder, OPUS_SET_BITRATE(kbps * 1000)) ||
            opus_encoder_ctl(encoder, OPUS_SET_COMPLEXITY(5)) ||
            (kbps <= 32 && opus_encoder_ctl(encoder, OPUS_SET_FORCE_CHANNELS(1))) ||
            (voice && opus_encoder_ctl(encoder, OPUS_SET_SIGNAL(OPUS_SIGNAL_VOICE)))) return -1;
    } else {
        decoder = opus_decoder_create(48000, 2, &err);
        if (!decoder || err != OPUS_OK) return -1;
    }
    return frames;
}

int compress_frame(void)
{
    return encoder ? opus_encode(encoder, pcm, frames, packet, sizeof(packet)) : -1;
}

int decompress_frame(int bytes)
{
    if (!decoder || bytes < 0 || bytes > (int)sizeof(packet)) return -1;
    // Zero bytes asks Opus to conceal a missing frame.
    return opus_decode(decoder, bytes ? packet : NULL, bytes, pcm, frames, 0);
}

