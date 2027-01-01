// Herself inside her world: the same living drawing, but standing in it. Walls hide her when she goes behind them, she has a shadow on the
// ground and a light of her own, so he finds her from afar. The drawing is photographed a few times a second from the page's own one.
const SIDE = 384, EVERY = 0.085, FOOT = [150, 238];   // the picture's side; seconds between pictures; where she stands in her drawing (300 wide)
const SPRITE = 'varying vec2 at; uniform vec2 foot; uniform float size, tilt; uniform vec2 soft; void main() { at = uv; vec2 p = ( uv - foot ) * size * soft; p = mat2( cos( tilt ), sin( tilt ), -sin( tilt ), cos( tilt ) ) * p; vec4 c = viewMatrix * modelMatrix * vec4( 0., 0., 0., 1. ); gl_Position = projectionMatrix * ( c + vec4( p, 0., 0. ) ); }';

export function herself(T, scene, svg) {
  const canvas = new OffscreenCanvas(SIDE, SIDE), x = canvas.getContext('2d'), map = new T.CanvasTexture(canvas), words = new XMLSerializer(), group = new T.Group(), foot = new T.Vector2(FOOT[0] / 300, 1 - FOOT[1] / 300);
  map.colorSpace = T.NoColorSpace; map.premultiplyAlpha = true; map.generateMipmaps = true; map.minFilter = T.LinearMipmapLinearFilter;
  const common = { depthWrite: false, blending: T.CustomBlending, blendSrc: T.OneFactor, blendDst: T.OneMinusSrcAlphaFactor };
  const body = new T.Mesh(new T.PlaneGeometry(1, 1), new T.ShaderMaterial({ vertexShader: SPRITE, uniforms: { map: { value: map }, foot: { value: foot }, size: { value: 1 }, tilt: { value: 0 }, soft: { value: new T.Vector2(1, 1) }, clear: { value: 0 } },
    fragmentShader: 'uniform sampler2D map; uniform float clear; varying vec2 at; void main() { vec4 m = texture2D( map, at ); if ( m.a < .06 ) discard; vec3 c = pow( m.rgb / m.a, vec3( 2.2 ) ); gl_FragColor = vec4( c * ( .9 + 2.9 * c ) * m.a * clear, m.a * clear ); }', ...common, depthWrite: true }));   // glass behind her is not drawn over her
  const light = new T.Mesh(body.geometry, new T.ShaderMaterial({ vertexShader: SPRITE, uniforms: { foot: { value: new T.Vector2(0.5, 0.36) }, size: { value: 1 }, tilt: { value: 0 }, soft: { value: new T.Vector2(1, 1) }, much: { value: 0 } },
    fragmentShader: 'uniform float much; varying vec2 at; void main() { float r = max( 0., 1. - length( at * 2. - 1. ) ); gl_FragColor = vec4( vec3( .8, .66, 1. ) * ( r * r * much ), 0. ); }', ...common }));
  const shade = new T.Mesh(new T.PlaneGeometry(1, 1).rotateX(-Math.PI / 2), new T.ShaderMaterial({ vertexShader: 'varying vec2 at; void main() { at = uv; gl_Position = projectionMatrix * modelViewMatrix * vec4( position, 1. ); }', uniforms: { much: { value: 0 } },
    fragmentShader: 'uniform float much; varying vec2 at; void main() { float r = max( 0., 1. - length( at * 2. - 1. ) ); gl_FragColor = vec4( vec3( 0. ), smoothstep( 0., .8, r ) * much ); }', ...common }));
  light.renderOrder = 1.8; shade.renderOrder = 1.7; body.renderOrder = 2; for (const o of [light, body]) o.frustumCulled = false;
  group.add(light, body); scene.add(group, shade); group.visible = shade.visible = false;
  // Star dust: when she flies she leaves a little of her own light behind, and it goes out softly.
  const MANY = 90, grain = new Float32Array(MANY * 3), born = new Float32Array(MANY).fill(-9), g = new T.BufferGeometry(); g.setAttribute('position', new T.BufferAttribute(grain, 3)); g.setAttribute('born', new T.BufferAttribute(born, 1));
  const trail = new T.Points(g, new T.ShaderMaterial({ uniforms: { time: { value: 0 }, big: { value: 1 } }, transparent: true, depthWrite: false, blending: T.AdditiveBlending,
    vertexShader: 'attribute float born; uniform float time, big; varying float k; varying float odd; void main() { k = clamp( 1. - ( time - born ) / 1.5, 0., 1. ); odd = fract( born * 7.3 ); vec4 c = viewMatrix * vec4( position - vec3( 0., ( 1. - k ) * ( 1. - k ) * 1.6, 0. ), 1. ); gl_Position = projectionMatrix * c; gl_PointSize = clamp( big * ( .5 + odd ) * ( .35 + k ) / max( 1., -c.z ), 0., 22. ); }',
    fragmentShader: 'varying float k; varying float odd; void main() { float r = length( gl_PointCoord * 2. - 1. ); float s = pow( max( 0., 1. - r ), 2.2 ); gl_FragColor = vec4( mix( vec3( 1., .82, .5 ), vec3( .78, .68, 1. ), step( .45, odd ) ) * s * k * k * 2.4, 1. ); }' }));
  trail.frustumCulled = false; trail.renderOrder = 1.9; trail.visible = false; scene.add(trail); let next_ = 0, due = 0, then = 0;
  function dust(t, at, lift, size, quick) {
    due = Math.min(4, due + Math.min(0.1, Math.max(0, t - then)) * quick * 46); then = t;
    for (; due >= 1; due--) { const a = Math.random() * 6.283, r = size * 0.2 * Math.sqrt(Math.random()); grain.set([at[0] + Math.cos(a) * r, at[1] + lift + size * (0.1 + 0.42 * Math.random()), at[2] + Math.sin(a) * r], next_ * 3); born[next_] = t; next_ = (next_ + 1) % MANY; g.attributes.position.needsUpdate = g.attributes.born.needsUpdate = true; }
    trail.material.uniforms.time.value = t; trail.material.uniforms.big.value = size * 42; trail.visible = true;
  }
  let busy = false, next = 0, seen = false, gone = false;
  function photograph() {
    busy = true; const copy = svg.cloneNode(true); copy.setAttribute('xmlns', 'http://www.w3.org/2000/svg'); copy.setAttribute('width', SIDE); copy.setAttribute('height', SIDE); for (const id of ['shadow', 'halo', 'orbit']) copy.querySelector(`#${id}`)?.remove();
    const i = new Image(); i.onload = () => { busy = false; if (gone) return; x.clearRect(0, 0, SIDE, SIDE); x.drawImage(i, 0, 0, SIDE, SIDE); map.needsUpdate = true; seen = true; }; i.onerror = () => { busy = false; };
    i.src = `data:image/svg+xml,${encodeURIComponent(words.serializeToString(copy))}`;
  }
  return {
    get seen() { return seen; },
    /** She stands at `at` (her feet), `lift` above the ground, `size` of her whole drawing, `clear` 0 to 1, `far` from his eye. */
    set(t, { at, lift = 0, size, clear = 1, tilt = 0, far = 30, ground = true, up = null, soft = 0, narrow = 0, quick = 0 }) {
      if (!busy && t >= next) { next = t + EVERY; photograph(); }
      group.visible = seen && clear > 0.01; shade.visible = group.visible && ground;
      group.position.set(at[0], at[1] + lift, at[2]); body.material.uniforms.size.value = size; body.material.uniforms.clear.value = clear; body.material.uniforms.tilt.value = tilt; body.material.uniforms.soft.value.set((1 - narrow) / (1 + soft), 1 + soft);
      dust(t, at, lift, size, quick * clear);
      light.material.uniforms.size.value = size * 2.1; light.material.uniforms.much.value = clear * Math.min(0.62, 0.1 + far / 190);
      if (up) shade.quaternion.copy(up); else shade.quaternion.identity();
      shade.position.set(at[0], at[1] + 0.09, at[2]); shade.scale.setScalar(size * (0.72 - Math.min(0.3, lift * 0.06))); shade.material.uniforms.much.value = 0.55 * clear / (1 + lift * 0.5);
    },
    hide() { group.visible = shade.visible = trail.visible = false; },
    close() { gone = true; scene.remove(group, shade, trail); for (const o of [body, light, shade, trail]) { o.geometry.dispose(); o.material.dispose(); } map.dispose(); },
  };
}
