// Offline authoring only. Retains existing WAV paths/GUIDs and the project's licensed recordings.
const fs = require('fs');
const path = require('path');
const os = require('os');
const root = path.resolve(__dirname, '..');
const destination = path.join(root, 'Assets/ProjectVector/Shared/Audio/Footsteps');
const rate = 44100;
function read(file) {
    const bytes = fs.readFileSync(file); let format, data;
    for (let offset = 12; offset + 8 <= bytes.length;) {
        const kind = bytes.toString('ascii', offset, offset + 4), size = bytes.readUInt32LE(offset + 4);
        if (kind === 'fmt ') format = { encoding: bytes.readUInt16LE(offset + 8), channels: bytes.readUInt16LE(offset + 10), rate: bytes.readUInt32LE(offset + 12), bits: bytes.readUInt16LE(offset + 22) };
        if (kind === 'data') data = bytes.subarray(offset + 8, offset + 8 + size);
        offset += size + 8 + size % 2;
    }
    if (!format || format.encoding !== 1 || format.bits !== 16 || format.rate !== rate || !data) throw Error('Unsupported source: ' + file);
    const mono = new Float64Array(data.length / (2 * format.channels));
    for (let i = 0; i < mono.length; i++) for (let channel = 0; channel < format.channels; channel++) mono[i] += data.readInt16LE((i * format.channels + channel) * 2) / (32768 * format.channels);
    return mono;
}
function write(file, samples) {
    const out = Buffer.alloc(44 + samples.length * 2);
    out.write('RIFF'); out.writeUInt32LE(out.length - 8, 4); out.write('WAVEfmt ', 8); out.writeUInt32LE(16, 16);
    out.writeUInt16LE(1, 20); out.writeUInt16LE(1, 22); out.writeUInt32LE(rate, 24); out.writeUInt32LE(rate * 2, 28);
    out.writeUInt16LE(2, 32); out.writeUInt16LE(16, 34); out.write('data', 36); out.writeUInt32LE(samples.length * 2, 40);
    for (let i = 0; i < samples.length; i++) out.writeInt16LE(Math.round(Math.max(-.999, Math.min(.999, samples[i])) * 32767), 44 + i * 2);
    fs.writeFileSync(file, out);
}
function filter(samples, cutoff, highpass) {
    // Butterworth response: remove rumble without a resonant bass bump.
    const w = 2 * Math.PI * cutoff / rate, c = Math.cos(w), alpha = Math.sin(w) / Math.sqrt(2);
    const a0 = 1 + alpha, a1 = -2 * c / a0, a2 = (1 - alpha) / a0;
    const b0 = (highpass ? 1 + c : 1 - c) / (2 * a0), b1 = (highpass ? -2 : 2) * b0, b2 = b0;
    let x1 = 0, x2 = 0, y1 = 0, y2 = 0;
    return samples.map(x => {
        const y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
        x2 = x1; x1 = x; y2 = y1; y1 = y;
        return y;
    });
}
function source(kind, variant) {
    const snow = kind === 'Sand', index = [3, 8, 11, 15][variant];
    return read(path.join(root, `Assets/ThirdParty/Footstep(Snow and Grass)/Stepssingle sound/${snow ? 'snow' : 'grass'}/${snow ? 'Snow' : 'Grass'}1 ${index}-Audio.wav`));
}
const reports = [], generated = {};
for (const [kind, duration, lowCut, highCut] of [['Stone', .34, 220, 4200], ['Metal', .32, 240, 4800], ['Wood', .34, 180, 3200], ['Grass', .34, 200, 5000], ['Sand', .34, 180, 3800]]) {
    for (let variant = 0; variant < 4; variant++) {
        let original = source(kind, variant);
        // Preserve the recorded contact -> sole roll -> friction envelope. Cropping at
        // the loudest impact and adding a low-passed body made every step a thump.
        const samples = new Float64Array(Math.round(rate * duration));
        const texture = filter(filter(original, lowCut, true), highCut, false);
        let peak = 0, square = 0;
        for (let i = 0; i < samples.length; i++) {
            const time = i / rate;
            const attack = .5 - .5 * Math.cos(Math.PI * Math.min(1, time / .012));
            const release = .5 - .5 * Math.cos(Math.PI * Math.min(1, (duration - time) / .080));
            samples[i] = texture[i] * attack * release;
            peak = Math.max(peak, Math.abs(samples[i])); square += samples[i] ** 2;
        }
        const rms = Math.sqrt(square / samples.length);
        // Conservative default mastering, independent of a user's saved volume slider.
        // Stay below the previous quiet master; do not compensate for removed bass
        // with a louder transient. Retain small differences between real contacts.
        const gain = Math.min(.022 * [1, .94, 1.03, .97][variant] / Math.max(rms, .000001), .18 / Math.max(peak, .000001));
        for (let i = 0; i < samples.length; i++) samples[i] *= gain;
        samples[0] = samples[samples.length - 1] = 0;
        let jump = 0;
        for (let i = 1; i < samples.length; i++) jump = Math.max(jump, Math.abs(samples[i] - samples[i - 1]));
        if (jump > .081 || peak * gain > .181) throw Error('Transient too sharp: ' + kind);
        write(path.join(destination, `${kind}${variant + 1}.wav`), samples);
        const bass = filter(samples, 150, false);
        const bassRatio = bass.reduce((sum, x) => sum + x * x, 0) / samples.reduce((sum, x) => sum + x * x, 0);
        reports.push(`${kind}${variant + 1}: ${duration}s, RMS=${(rms * gain).toFixed(4)}, peak=${(peak * gain).toFixed(4)}, max sample jump=${jump.toFixed(4)}, sub-150Hz energy=${(bassRatio * 100).toFixed(1)}%`);
        generated[kind + variant] = samples;
    }
}
// Review artifact, outside the repository: eight contacts at the authored .72s gait cycle.
const preview = new Float64Array(rate * 4);
for (let step = 0; step < 8; step++) {
    const offset = Math.round((.2 + step * .36) * rate), clip = generated['Stone' + step % 4];
    for (let i = 0; i < clip.length; i++) preview[offset + i] += clip[i] * .8 * .6;
}
write(path.join(os.tmpdir(), 'VectorFootstepsPreview.wav'), preview);
write(path.join(os.tmpdir(), 'VectorFootstepsSolePreview.wav'), preview);
fs.writeFileSync(path.join(os.tmpdir(), 'VectorFootstepsAudio.txt'), reports.join('\n'));
console.log(reports.join('\n'));
