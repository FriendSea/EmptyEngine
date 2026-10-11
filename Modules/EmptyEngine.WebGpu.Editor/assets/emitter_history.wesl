// The trail of an Effect's emitter: the transforms it had over the last SimulationHistoryDuration seconds.
// A vertex shader that reads it places each particle where the emitter was when the particle was born.
//
// import EmptyEngine_WebGpu::emitter_history::emitter_sample_at;
import package::Effect::fx;

const HISTORY_CAPACITY: i32 = 128;

struct EmitterHistorySample {
    transform: mat4x4<f32>,
    time: vec4<f32>, // x = the time the sample was taken, y: 1 = emitting
};

struct EmitterHistory {
    header: vec4<f32>, // x = sample count, y = newest sample index, z = sample interval
    samples: array<EmitterHistorySample, 128>,
};
@group(0) @binding(31) var<storage, read> emitter_history: EmitterHistory;

fn history_index(newest: i32, steps_back: i32) -> u32 {
    return u32((newest - steps_back + HISTORY_CAPACITY) % HISTORY_CAPACITY);
}

fn interpolate_transform(a: mat4x4<f32>, b: mat4x4<f32>, amount: f32) -> mat4x4<f32> {
    return mat4x4<f32>(
        mix(a[0], b[0], amount),
        mix(a[1], b[1], amount),
        mix(a[2], b[2], amount),
        mix(a[3], b[3], amount));
}

// The emitter as it was `age` seconds ago.
fn emitter_sample_at(age: f32) -> EmitterHistorySample {
    let count = max(i32(emitter_history.header.x + 0.5), 1);
    let newest_index = i32(emitter_history.header.y + 0.5);
    let newest = emitter_history.samples[u32(newest_index)];
    let wanted_time = fx.time - age;

    // Interpolate to the current transform so newly born particles do not lag behind the emitter.
    if (wanted_time >= newest.time.x) {
        let remaining = fx.time - newest.time.x;
        let amount = clamp((wanted_time - newest.time.x) / max(remaining, 0.00001), 0.0, 1.0);
        return EmitterHistorySample(
            interpolate_transform(newest.transform, fx.current_transform, amount),
            vec4<f32>(wanted_time, fx.emission.x, 0.0, 0.0));
    }

    let interval = max(emitter_history.header.z, 0.00001);
    let steps = clamp((newest.time.x - wanted_time) / interval, 0.0, f32(count - 1));
    let newer_steps = i32(floor(steps));
    let older_steps = min(newer_steps + 1, count - 1);
    let newer = emitter_history.samples[history_index(newest_index, newer_steps)];
    let older = emitter_history.samples[history_index(newest_index, older_steps)];
    let amount = fract(steps);
    let emission_enabled = select(newer.time.y, older.time.y, amount >= 0.5);
    return EmitterHistorySample(
        interpolate_transform(newer.transform, older.transform, amount),
        vec4<f32>(wanted_time, emission_enabled, 0.0, 0.0));
}
