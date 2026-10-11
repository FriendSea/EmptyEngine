// The varyings every bundled vertex shader writes. A fragment shader that takes only these works with every component kind.
//
// import EmptyEngine_WebGpu::varyings::Varyings;
struct Varyings {
    @builtin(position) position: vec4<f32>,
    @location(0) uv: vec2<f32>,
    @location(1) color: vec4<f32>,
    @location(2) viewDepth: f32,
    @location(3) normal: vec3<f32>,
};
