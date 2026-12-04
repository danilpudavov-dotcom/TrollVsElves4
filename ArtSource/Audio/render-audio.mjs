import { mkdirSync, writeFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

const folder = new URL('../../VS01/Assets/_Game/Resources/Audio/', import.meta.url);
mkdirSync(folder, { recursive: true });
const rate = 32000;
const tau = 2 * Math.PI;
const hz = note => 440 * 2 ** ((note - 69) / 12);

function track(seconds, channels = 1) {
    return Array.from({ length: channels }, () => new Float32Array(Math.round(seconds * rate)));
}

function layer(target, start, duration, gain, pan, voice) {
    const first = Math.round(start * rate);
    const count = Math.min(Math.round(duration * rate), target[0].length - first);
    const channels = target.length === 2 ? [Math.sqrt((1 - pan) / 2), Math.sqrt((1 + pan) / 2)] : [1];
    for (let n = 0; n < count; n++) {
        const t = n / rate;
        const fade = Math.min(1, t / .008, (count - n - 1) / (rate * .045));
        const value = voice(t) * gain * fade;
        for (let i = 0; i < channels.length; i++) target[i][first + n] += value * channels[i];
    }
}

function resonator(frequency, modes) {
    return t => modes.reduce((value, [multiple, gain, decay]) =>
        value + gain * Math.exp(-t * decay) * Math.sin(tau * frequency * multiple * t), 0);
}

const wood = [[1, .63, 24], [1.73, .21, 49], [3.19, .095, 67]];
const stone = [[1, .68, 16], [1.54, .23, 23], [2.91, .095, 37], [5.1, .035, 68]];
const bell = [[1, .67, 5], [2.01, .20, 10], [2.77, .09, 17], [4.1, .04, 25]];
const strings = [[1, .72, 2.4], [2.01, .17, 4], [3.004, .076, 8], [4.08, .03, 14]];

function note(target, at, midi, duration, level, pan = 0, modes = strings) {
    const voice = resonator(hz(midi), modes);
    layer(target, at, duration, level, pan, voice);
    if (target.length === 2) {
        layer(target, at + .105, duration, level * .13, -pan, voice);
        layer(target, at + .246, duration, level * .07, pan / 2, voice);
    }
}

function save(name, data, db) {
    const peak = data.reduce((max, channel) =>
        channel.reduce((value, sample) => Math.max(value, Math.abs(sample)), max), 0);
    const gain = 10 ** (db / 20) / peak;
    const channels = data.length;
    const bytes = data[0].length * channels * 2;
    const wav = Buffer.alloc(44 + bytes);
    wav.write('RIFF', 0);
    wav.writeUInt32LE(36 + bytes, 4);
    wav.write('WAVEfmt ', 8);
    wav.writeUInt32LE(16, 16);
    wav.writeUInt16LE(1, 20);
    wav.writeUInt16LE(channels, 22);
    wav.writeUInt32LE(rate, 24);
    wav.writeUInt32LE(rate * channels * 2, 28);
    wav.writeUInt16LE(channels * 2, 32);
    wav.writeUInt16LE(16, 34);
    wav.write('data', 36);
    wav.writeUInt32LE(bytes, 40);
    for (let frame = 0; frame < data[0].length; frame++)
        for (let channel = 0; channel < channels; channel++)
            wav.writeInt16LE(Math.round(data[channel][frame] * gain * 32767), 44 + (frame * channels + channel) * 2);
    writeFileSync(fileURLToPath(new URL(name + '.wav', folder)), wav);
}

function cue(name, seconds, events, peak) {
    const data = track(seconds);
    for (const [at, midi, duration, level, modes] of events) note(data, at, midi, duration, level, 0, modes);
    save(name, data, peak);
}

const beat = 60 / 76;
const music = track(64 * beat, 2);
const harmony = [
    [50, 57, 62, 65], [46, 53, 60, 65], [48, 55, 62, 67], [45, 52, 60, 64],
    [50, 57, 62, 69], [43, 50, 58, 65], [46, 53, 60, 65], [45, 52, 57, 64],
    [50, 57, 62, 65], [46, 53, 62, 65], [48, 55, 60, 67], [45, 52, 60, 64],
    [43, 50, 58, 62], [46, 53, 60, 65], [45, 52, 60, 64], [50, 57, 62, 65]
];
const melody = [
    [[.5, 69], [2, 65], [3, 64]], [[0, 62], [2.5, 65]], [[.5, 67], [2, 72]], [[1, 69], [2.5, 64]],
    [[0, 65], [1.5, 69], [3, 74]], [[1, 72], [2.5, 70]], [[.5, 69], [2, 65]], [[1.5, 64]],
    [[.5, 69], [2, 65]], [[0, 62], [2, 65], [3, 69]], [[1, 67], [2.5, 72]], [[.5, 71], [2, 69]],
    [[0, 67], [1.5, 65], [3, 62]], [[.5, 65], [2, 69]], [[.75, 64], [2, 67]], [[.5, 62]]
];
for (const [bar, chord] of harmony.entries()) {
    const at = bar * 4 * beat + .055;
    note(music, at, chord[0], 2.5, .40, -.28);
    note(music, at + beat, chord[1], 1.65, .21, -.18);
    note(music, at + 2.25 * beat, chord[2], 1.35, .15, .12);
    if (bar < 15) note(music, at + 3 * beat, chord[3], 1.2, .12, -.3);
    for (const [offset, midi] of melody[bar])
        note(music, at + offset * beat, midi, 1.45, .29, .22, bar % 4 === 2 ? bell : strings);
}
save('MenuHarp', music, -10);
cue('UiTap', .14, [[0, 73, .135, .8, wood], [.019, 81, .10, .22, wood]], -14);
cue('Confirm', .44, [[0, 65, .28, .54, wood], [.104, 72, .32, .48, bell]], -13);
cue('Strike', .24, [[0, 41, .18, .83, stone], [.017, 63, .18, .33, wood]], -12);
cue('Arrow', .18, [[0, 55, .13, .52, wood], [.018, 78, .15, .58, strings]], -16);
cue('Crush', .49, [[0, 38, .36, .86, stone], [.04, 51, .38, .36, stone]], -11);
cue('Quake', .61, [[0, 34, .34, .75, stone], [.113, 42, .38, .57, stone], [.215, 37, .35, .4, stone]], -11);
cue('Fury', .57, [[0, 45, .48, .6, stone], [.13, 57, .41, .46, bell]], -12);
cue('UnderAttack', .60, [[0, 63, .35, .64, bell], [.22, 58, .36, .51, wood]], -13);
cue('Critical', .73, [[0, 64, .31, .70, bell], [.19, 62, .28, .6, bell], [.39, 57, .31, .52, wood]], -12);
cue('Fall', .60, [[0, 50, .41, .62, strings], [.16, 43, .4, .45, stone]], -13);
cue('Return', .77, [[0, 57, .44, .68, strings], [.17, 64, .52, .55, bell]], -13);
cue('Victory', 1.6, [[0, 62, .8, .61], [.21, 66, .7, .54], [.40, 69, .8, .45], [.62, 74, .94, .46, bell]], -11);
cue('Defeat', 1.51, [[0, 65, .75, .62], [.28, 62, .86, .51], [.55, 57, .9, .51]], -12);
