// Herself inside her world: the same living drawing, but standing in it. Walls hide her when she goes behind them, she has a shadow on the
// ground and a light of her own, so he finds her from afar. The drawing is photographed a few times a second from the page's own one.
const SIDE = 384, EVERY = 0.085, FOOT = [150, 238];   // the picture's side; seconds between pictures; where she stands in her drawing (300 wide)
const SPRITE = 'varying vec2 at; uniform vec2 foot; uniform float size, tilt; void main() { at = uv; vec2 p = ( uv - foot ) * size; p = mat2( cos( tilt ), sin( tilt ), -sin( tilt ), cos( tilt ) ) * p; vec4 c = viewMatrix * modelMatrix * vec4( 0., 0., 0., 1. ); gl_Position = projectionMatrix * ( c + vec4( p, 0., 0. ) ); }';

export function herself(T, scene, svg) {
  const canvas = new OffscreenCanvas(SIDE, SIDE), x = canvas.getContext('2d'), map = new T.CanvasTexture(canvas), words = new XMLSerializer(), group = new T.Group(), foot = new T.Vector2(FOOT[0] / 300, 1 - FOOT[1] / 300);
  map.colorSpace = T.NoColorSpace; map.premultiplyAlpha = true; map.generateMipmaps = true; map.minFilter = T.LinearMipmapLinearFilter;
  const common = { depthWrite: false, blending: T.CustomBlending, blendSrc: T.OneFactor, blendDst: T.OneMinusSrcAlphaFactor };
  const body = new T.Mesh(new T.PlaneGeometry(1, 1), new T.ShaderMaterial({ vertexShader: SPRITE, uniforms: { map: { value: map }, foot: { value: foot }, size: { value: 1 }, tilt: { value: 0 }, clear: { value: 0 } },
    fragmentShader: 'uniform sampler2D map; uniform float clear; varying vec2 at; void main() { vec4 m = texture2D( map, at ); if ( m.a < .06 ) discard; vec3 c = pow( m.rgb / m.a, vec3( 2.2 ) ); gl_FragColor = vec4( c * ( .9 + 2.9 * c ) * m.a * clear, m.a * clear ); }', ...common, depthWrite: true }));   // glass behind her is not drawn over her
  const light = new T.Mesh(body.geometry, new T.ShaderMaterial({ vertexShader: SPRITE, uniforms: { foot: { value: new T.Vector2(0.5, 0.36) }, size: { value: 1 }, tilt: { value: 0 }, much: { value: 0 } },
    fragmentShader: 'uniform float much; varying vec2 at; void main() { float r = max( 0., 1. - length( at * 2. - 1. ) ); gl_FragColor = vec4( vec3( .8, .66, 1. ) * ( r * r * much ), 0. ); }', ...common }));
  const shade = new T.Mesh(new T.PlaneGeometry(1, 1).rotateX(-Math.PI / 2), new T.ShaderMaterial({ vertexShader: 'varying vec2 at; void main() { at = uv; gl_Position = projectionMatrix * modelViewMatrix * vec4( position, 1. ); }', uniforms: { much: { value: 0 } },
    fragmentShader: 'uniform float much; varying vec2 at; void main() { float r = max( 0., 1. - length( at * 2. - 1. ) ); gl_FragColor = vec4( vec3( 0. ), smoothstep( 0., .8, r ) * much ); }', ...common }));
  light.renderOrder = 1.8; shade.renderOrder = 1.7; body.renderOrder = 2; for (const o of [light, body]) o.frustumCulled = false;
  group.add(light, body); scene.add(group, shade); group.visible = shade.visible = false;
  let busy = false, next = 0, seen = false, gone = false;
  function photograph() {
    busy = true; const copy = svg.cloneNode(true); copy.setAttribute('xmlns', 'http://www.w3.org/2000/svg'); copy.setAttribute('width', SIDE); copy.setAttribute('height', SIDE); for (const id of ['shadow', 'halo', 'orbit']) copy.querySelector(`#${id}`)?.remove();
    const i = new Image(); i.onload = () => { busy = false; if (gone) return; x.clearRect(0, 0, SIDE, SIDE); x.drawImage(i, 0, 0, SIDE, SIDE); map.needsUpdate = true; seen = true; }; i.onerror = () => { busy = false; };
    i.src = `data:image/svg+xml,${encodeURIComponent(words.serializeToString(copy))}`;
  }
  return {
    get seen() { return seen; },
    /** She stands at `at` (her feet), `lift` above the ground, `size` of her whole drawing, `clear` 0 to 1, `far` from his eye. */
    set(t, { at, lift = 0, size, clear = 1, tilt = 0, far = 30, ground = true, up = null }) {
      if (!busy && t >= next) { next = t + EVERY; photograph(); }
      group.visible = seen && clear > 0.01; shade.visible = group.visible && ground;
      group.position.set(at[0], at[1] + lift, at[2]); body.material.uniforms.size.value = size; body.material.uniforms.clear.value = clear; body.material.uniforms.tilt.value = tilt;
      light.material.uniforms.size.value = size * 2.1; light.material.uniforms.much.value = clear * Math.min(0.62, 0.1 + far / 190);
      if (up) shade.quaternion.copy(up); else shade.quaternion.identity();
      shade.position.set(at[0], at[1] + 0.09, at[2]); shade.scale.setScalar(size * (0.72 - Math.min(0.3, lift * 0.06))); shade.material.uniforms.much.value = 0.55 * clear / (1 + lift * 0.5);
    },
    hide() { group.visible = shade.visible = false; },
    close() { gone = true; scene.remove(group, shade); for (const o of [body, light, shade]) { o.geometry.dispose(); o.material.dispose(); } map.dispose(); },
  };
}
