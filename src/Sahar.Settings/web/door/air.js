// The grains between her and her world, over his own screen: her drawing scatters, the night opens from inside her, and each grain goes to
// its place in the sky; the way back is the same, turned round. Clear where nothing is drawn. (From the film he accepted, 2027-01-01.)
const GRAINS = `#version 300 es
layout(location=0) in vec2 a; layout(location=1) in vec2 b; layout(location=2) in vec4 ca; layout(location=3) in vec4 cb; layout(location=4) in vec2 s;
uniform float t, time, shown, u, dot_; uniform vec2 c, size; out vec4 col;
void main() {
  float far = length( a - c ) / ( 125. * u ), k = clamp( t * 1.9 - s.x * .5 - ( 1. - far ) * .4, 0., 1. );
  float e = k * k * ( 3. - 2. * k ), m = sin( 3.14159 * e ); vec2 d = normalize( b - a + .01 ), n = vec2( -d.y, d.x ), p = mix( a, b, e );
  p += u * n * m * ( 90. + 120. * s.y ) * ( s.x > .5 ? 1. : .35 ) * sin( 1.2 + s.y * 2. );
  p += u * m * 26. * vec2( sin( p.y / u * .012 + time * 2. + s.y * 6. ), cos( p.x / u * .011 + time * 1.7 + s.x * 6. ) ); p += u * 1.2 * e * vec2( sin( time * 1.5 + s.x * 40. ), cos( time * 1.3 + s.y * 33. ) );
  float z = 1. + m * ( s.y > .93 ? 5. : 1.1 ) * s.x; gl_Position = vec4( p.x / size.x * 2. - 1., 1. - p.y / size.y * 2., 0., 1. ); gl_PointSize = dot_ * mix( 2.3, 1.8, e ) * z;
  vec3 q = mix( ca.rgb, cb.rgb * 1.25 + .03, smoothstep( .15, .85, e ) ); q = mix( q, vec3( .80, .72, 1. ), m * .45 ); col = vec4( q, 1. ) * ( mix( .95, .85, e ) / mix( 1., z, .75 ) ) * shown;
}`;
const ROUND = `#version 300 es
precision mediump float; in vec4 col; out vec4 o; void main() { vec2 d = gl_PointCoord * 2. - 1.; float r = dot( d, d ); if ( r > 1. ) discard; o = col * smoothstep( 1., .25, r ); }`;
const SHEET = `#version 300 es
void main() { vec2 p = vec2( gl_VertexID == 1 ? 3. : -1., gl_VertexID == 2 ? 3. : -1. ); gl_Position = vec4( p, 0., 1. ); }`;
const NIGHT = `#version 300 es
precision highp float; uniform float wide, night, whole, dot_, u; uniform vec2 c, size; out vec4 o;
void main() {
  vec2 p = vec2( gl_FragCoord.x, size.y * dot_ - gl_FragCoord.y ) / dot_; float r = length( p - c ) / ( u * ( 30. + 2100. * wide ) );
  const float at[6] = float[6]( 0., .35, .62, .8, .92, 1. ); const vec4 k[6] = vec4[6]( vec4( 51, 36, 111, 255 ), vec4( 38, 29, 94, 255 ), vec4( 44, 34, 108, 219 ), vec4( 108, 84, 190, 107 ), vec4( 190, 166, 240, 36 ), vec4( 214, 196, 250, 0 ) );
  vec4 v = r >= 1. ? k[5] : k[0]; for ( int i = 0; i < 5; i++ ) if ( r >= at[i] && r < at[i + 1] ) v = mix( k[i], k[i + 1], ( r - at[i] ) / ( at[i + 1] - at[i] ) );
  v /= 255.; v.a *= night; v.rgb *= v.a; o = mix( v, vec4( .094, .078, .275, 1. ), whole );
  o.rgb += o.a * ( fract( sin( dot( gl_FragCoord.xy, vec2( 12.9898, 78.233 ) ) ) * 43758.5453 ) - .5 ) / 255.;
}`;

/** `from`/`to`: places on the window (x, y each), `ca`/`cb`: colours there (rgba bytes), `seeds`: two numbers a grain. */
export function openAir(canvas, { from, to, ca, cb, seeds, centre, unit }) {
  const gl = canvas.getContext('webgl2', { alpha: true, premultipliedAlpha: true, antialias: false, depth: false, powerPreference: 'low-power' });
  if (!gl) throw new Error('webgl2');
  const shader = (type, code) => { const o = gl.createShader(type); gl.shaderSource(o, code); gl.compileShader(o); return o; };
  const program = (v, f) => {
    const p = gl.createProgram(); gl.attachShader(p, shader(gl.VERTEX_SHADER, v)); gl.attachShader(p, shader(gl.FRAGMENT_SHADER, f)); gl.linkProgram(p);
    if (!gl.getProgramParameter(p, gl.LINK_STATUS)) throw new Error('shader');
    return { p, at: (n) => gl.getUniformLocation(p, n) };
  };
  const dots = program(GRAINS, ROUND), night = program(SHEET, NIGHT), full = gl.createVertexArray(), many = gl.createVertexArray();
  gl.bindVertexArray(many);
  const buffers = [[from, 2, gl.FLOAT], [to, 2, gl.FLOAT], [ca, 4, gl.UNSIGNED_BYTE], [cb, 4, gl.UNSIGNED_BYTE], [seeds, 2, gl.FLOAT]].map(([data, n, type], i) => {
    const b = gl.createBuffer(); gl.bindBuffer(gl.ARRAY_BUFFER, b); gl.bufferData(gl.ARRAY_BUFFER, data, gl.STATIC_DRAW); gl.enableVertexAttribArray(i); gl.vertexAttribPointer(i, n, type, type !== gl.FLOAT, 0, 0); return b;
  });
  gl.enable(gl.BLEND); gl.blendFunc(gl.ONE, gl.ONE_MINUS_SRC_ALPHA);
  let w = 1, h = 1, ratio = 1;
  return {
    size(a, b, r) { w = a; h = b; ratio = r; canvas.width = Math.round(a * r); canvas.height = Math.round(b * r); gl.viewport(0, 0, canvas.width, canvas.height); },
    /** The grains go to these places (their colours stay): his eye has moved since they left. */
    aim(places) { gl.bindBuffer(gl.ARRAY_BUFFER, buffers[1]); gl.bufferData(gl.ARRAY_BUFFER, places, gl.STATIC_DRAW); },
    draw({ t, night: dark, wide, whole, grains }, time, count) {
      gl.clearColor(0, 0, 0, 0); gl.clear(gl.COLOR_BUFFER_BIT);
      if (dark > 0 || whole > 0) {
        gl.useProgram(night.p); gl.bindVertexArray(full);
        gl.uniform1f(night.at('wide'), wide); gl.uniform1f(night.at('night'), dark); gl.uniform1f(night.at('whole'), whole); gl.uniform1f(night.at('dot_'), ratio); gl.uniform1f(night.at('u'), unit); gl.uniform2f(night.at('c'), ...centre); gl.uniform2f(night.at('size'), w, h);
        gl.drawArrays(gl.TRIANGLES, 0, 3);
      }
      if (grains <= 0) return;
      gl.useProgram(dots.p); gl.bindVertexArray(many);
      gl.uniform1f(dots.at('t'), t); gl.uniform1f(dots.at('time'), time); gl.uniform1f(dots.at('shown'), grains); gl.uniform1f(dots.at('u'), unit); gl.uniform1f(dots.at('dot_'), ratio); gl.uniform2f(dots.at('c'), ...centre); gl.uniform2f(dots.at('size'), w, h);
      gl.drawArrays(gl.POINTS, 0, count);
    },
    close() { gl.getExtension('WEBGL_lose_context')?.loseContext(); },
  };
}
