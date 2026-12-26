// DarkSign porter adapter for @cccode/fxr: reads a DS3 effect, renumbers it and its resources, writes it for Elden Ring.
import { FXR, Game, ProxyNode, GenericNode, NodeType, Action, SFXReference, BasicNode, BillboardEx, NodeSound, BlendMode, PointLight, SpotLight, Distortion, RadialBlur, Model, StaticNodeTransform, RandomNodeTransform, anyValueMult } from './fxr.js';

export function inspect(bytes) {
  const fxr = FXR.read(bytes, Game.DarkSouls3);
  const r = fxr.getResources();
  const nodeSounds = [...fxr.root.walk()].flatMap(audios).filter(a => a.sound > 0);
  const heldSounds = nodeSounds.filter(a => a.unk_ds3_f1_2 === true).map(a => a.sound);
  // Sounds the effect plays without holding them: a node's sound with the flag clear, and every sound it plays any
  // other way (on each emission). Nothing ends these when the effect ends.
  const unheldSounds = [...new Set([...nodeSounds.filter(a => a.unk_ds3_f1_2 !== true).map(a => a.sound),
    ...r.sounds.filter(s => s > 0 && !heldSounds.includes(s))])];
  return JSON.stringify({
    id: fxr.id, sfx: fxr.getReferences().sfx,
    textures: [...new Set(r.textures.map(t => t.resource))], models: r.models, anibnds: r.anibnds, sounds: r.sounds,
    heldSounds, unheldSounds,
    ...look(fxr),
  });
}

// What an effect does to the light around it, for the lamps the port places at DS3's flames (FlameLights):
// lights = the point and spot lights it carries itself; glow = the things it draws that add light to the picture
// (the additive blends: Add, and Unk0 and Unk7, which the library finds to work like it; flames, embers, glows.
// Smoke and fog blend normally); glowColour = the mean colour those are
// drawn in (their colour values multiplied; an animated value counts at its last keyframe), or null when none
// could be read.
function look(fxr) {
  let lights = 0, glow = 0, n = 0;
  const sum = [0, 0, 0];
  for (const action of fxr.root.walkActions()) {
    if (action instanceof PointLight || action instanceof SpotLight) { lights++; continue; }
    if (!action || !('blendMode' in action)) continue;
    const mode = typeof action.blendMode === 'number' ? action.blendMode : action.blendMode?.value;
    if (mode !== BlendMode.Add && mode !== BlendMode.Unk0 && mode !== BlendMode.Unk7) continue;
    glow++;
    const colour = [1, 1, 1];
    let read = false;
    for (const name of ['color1', 'color2', 'color3']) {
      const c = colourOf(action[name]);
      if (!c) continue;
      read = true;
      for (let i = 0; i < 3; i++) colour[i] *= c[i];
    }
    if (read) { n++; for (let i = 0; i < 3; i++) sum[i] += colour[i]; }
  }
  return { lights, glow, glowColour: n > 0 ? sum.map(v => v / n) : null };
}

// A colour value of an action as [r, g, b]: a plain value, or the last keyframe (or the value) of an animated one.
function colourOf(value) {
  if (Array.isArray(value)) return value.length >= 3 && value.every(v => typeof v === 'number') ? value : null;
  if (!value || typeof value !== 'object') return null;
  if (Array.isArray(value.keyframes) && value.keyframes.length > 0) return colourOf(value.keyframes[value.keyframes.length - 1].value);
  return colourOf(value.value);
}

// The sound actions of a node: the library keeps them on the node's configs (root.nodes[..].configs[..].nodeAudio).
function audios(node) {
  return [node, ...(Array.isArray(node.configs) ? node.configs : [])].map(c => c?.nodeAudio).filter(a => a && typeof a === 'object');
}

// map: { "sfx": {old: new}, "0": textures, "1": models, "2": anibnds, "3": sounds, "once": held sounds play once,
//        "held": DS3 sounds that stay held although "once" is set,
//        "strength": how bright an effect is drawn over DS3 { DS3 effect ID or "all": strength } (EffectStrength.cs),
//        "lights": how strong the point lights it carries are over DS3's, the same way,
//        "litModels": DS3 models with lit materials only,
//        "move": effects that hang elsewhere, for the ones the program plays on a dummy poly that isn't where DS3's is
//                { DS3 effect ID: [x, y, z] in metres } (ProgramEffects.cs) }
export function convert(bytes, newId, mapJson) {
  const map = JSON.parse(mapJson);
  const fxr = FXR.read(bytes, Game.DarkSouls3);
  const strength = map.strength?.[fxr.id] ?? map.strength?.all ?? 1;
  const lightStrength = map.lights?.[fxr.id] ?? map.lights?.all;
  const id = fxr.id;
  fxr.id = newId;
  // A node's sound (action 75: sound, a number, a flag). With the flag set the sound runs for as long as the node
  // lives; Elden Ring ends it with the sound's Stop event when the node is gone (inferred: see FxrPort's
  // StoppableSounds). A ported sound without a Stop event can't be ended and kept playing after the effect was gone
  // (the ice blade of Friede's art), so with map.once the flag is cleared and the sound plays through once. The
  // sounds in map.held (DS3 numbers) have a Stop event: they keep the flag. This runs before the sounds are renumbered.
  const held = map.held ?? {};
  if (map.once?.all)
    for (const node of fxr.root.walk())
      for (const audio of audios(node))
        if (audio.unk_ds3_f1_2 === true && !held[audio.sound]) audio.unk_ds3_f1_2 = false;
  // DS3's billboards have no lighting field; Elden Ring's do, and one that doesn't set it is drawn unlit, at its own
  // colour whatever light it stands in: as DS3 draws all of them. They stay that way. From PR #201 (2026-11-12) DS3's
  // smoke and fog cards (Normal and Unk6 blend) were lit as Elden Ring lights most of its own (-2), after a white
  // blob in map 2's courtyards; lit, they vanished wherever the sun doesn't reach, and that is where DS3 lays its fog
  // banks: in game at the High Wall's Knight's Rest (m30's fog cards f830050/f830202 along the wall, 2026-12-23) the
  // lit cards drew nothing in the wall's shade, unlit (-1) they drew the drifting bank DS3 shows there, Elden Ring's
  // plain lit (0) nothing either, and unlit at half colour too faint. The haze strength that PR also fixed (MapAtmosphere's
  // fog colours at DS3's strength) was the white blob's other half and stays. The third half was the exposure: at 3.9
  // the unlit cards glowed blue-white in dark rooms; at DS3's tone curve and exposure 1.4 (PR #509) they are DS3's grey
  // banks in daylight shade and show no glow in the dark places checked (Cathedral, Catacombs, Irithyll Dungeon,
  // Farron Keep, High Wall storeroom and garden; 2026-12-23, erref fog3/fog4).
  // With map.lights, the point and spot lights DS3's effects carry get Elden Ring's light settings (erLight, erSpot).
  if (map.lights?.all)
    for (const action of fxr.root.walkActions())
      if (action instanceof PointLight) erLight(action, lightStrength);
      else if (action instanceof SpotLight) erSpot(action, lightStrength);
  if (map.move?.[id]) for (const node of fxr.root.nodes) move(node, map.move[id]);
  // Before the models are renumbered: map.litModels has DS3's numbers.
  if (strength !== 1)
    for (const action of fxr.root.walkActions())
      if (glows(action, map.litModels ?? {}))
        action.rgbMultiplier = anyValueMult(strength, action.rgbMultiplier);
  fxr.root.remapResources((type, resource) => map[type]?.[resource] ?? resource);
  const sfx = map.sfx ?? {};
  for (const node of fxr.root.walk()) {
    if (node instanceof ProxyNode) {
      node.sfx = sfx[node.sfx] ?? node.sfx;
    } else if (node instanceof GenericNode && node.type === NodeType.Proxy && node.actions.length > 0) {
      const a = node.actions[0];
      if (a instanceof SFXReference) a.sfx = sfx[a.sfx] ?? a.sfx;
      else if (a instanceof Action) a.fields1[0].value = sfx[a.fields1[0].value] ?? a.fields1[0].value;
    }
  }
  return new Uint8Array(fxr.toArrayBuffer(Game.EldenRing));
}

// Moves a node and all it holds: its own place where it has one, else (a node that only picks among its children by distance)
// that of each of its children.
function move(node, by) {
  const configs = (node.configs ?? []).filter(c => 'nodeTransform' in c);
  if (configs.length === 0) {
    for (const child of node.nodes ?? []) move(child, by);
    return;
  }
  for (const config of configs) {
    const at = config.nodeTransform;
    if (at instanceof StaticNodeTransform || at instanceof RandomNodeTransform) at.offset = at.offset.map((v, i) => v + by[i]);
    else config.nodeTransform = new StaticNodeTransform({ offset: by });
  }
}

// Whether an action draws in its own light and so takes the effects' strength (EffectStrength.cs says why). Every action DS3's
// effects draw with has an rgbMultiplier, but for the light shaft (LightShaft, f000700014), which Elden Ring lacks.
function glows(action, litModels) {
  if (!action || typeof action !== 'object' || !('rgbMultiplier' in action)) return false;
  // A heat shimmer and a blur draw the scene itself.
  if (action instanceof Distortion || action instanceof RadialBlur) return false;
  // The scene's light lights these.
  if (action instanceof Model && litModels[largest(action.model)]) return false;
  // A filter over the scene.
  const mode = typeof action.blendMode === 'number' ? action.blendMode : action.blendMode?.value;
  return mode !== BlendMode.Multiply;
}

// A DS3 point light (a weapon's glow, a spell, a torch, a candle), so that Elden Ring lights a wall with it as DS3 does.
// Both games draw an effect's light with the shader of their maps' lamps (GXRend_TileBasedLighting, read 2026-12-24;
// MapLampStrength.cs has the formulas), so it takes the lamps' rule:
// - Falloff: DS3's (1 - d / R)^2 has no setting. In Elden Ring unk_ds3_p2_0 is the size of the light source in metres, and
//   0.28 of the reach draws DS3's curve. DS3 has 0.01 or 1 in this field and does not read it for the falloff. Up to
//   1.0.111x the 0.01 lights took 0.25 m, chosen by eye with lights too strong for their reach: a light of 4 m had 2% of
//   its strength left at 2 m, DS3's has 25% (the Cathedral's wall torches, f800022, reach 5 m, its candles, f839010, 2 m).
// - Strength: the lamps' (map.lights, from EffectStrength.LightOf). It belongs to the lit scene and not to what the effect
//   draws, so it does not follow the exposure. DS3 keeps a light's strength in its colour's fourth byte, 10 for a
//   strength of 1 (PointUnit).
// - No dimming in daylight (adaptation 0) and no glow in the air (volume density 0): DS3 has neither.
// - Highlight: Elden Ring smears it over the source, which is metres wide here, so there is more of it than in DS3 and it is
//   turned down. How far depends on what DS3 does with the same field: it caps the highlight's power at 100 times the value.
//   0.01 (half of the lights, the bonfires and candles among them) makes it as wide and soft as it gets, on a mirror too; 1 leaves
//   a narrow one. The best strengths for each, by both formulas over floors, walls and columns round lights of 1.5 to 6 m
//   reach on stone, wet stone and metal, bring the difference to DS3 from 0.103 to 0.094 and from 0.189 to 0.111 (highlight
//   three times the diffuse light, as the torches have). A second small light for the narrow ones, as the maps' lamps get,
//   would reach 0.103: too little for twice the lights.
// Colours, reach, flicker, shadows and fade times stay DS3's.
const SourceSize = 0.28;
const SoftBelow = 0.15, SoftShine = 0.6, NarrowShine = 0.25;
// The fxr library reads a DS3 point light's strength as byte / 25.5 and a spot light's as byte / 10. The unit is 10 for both:
// in a DS3 frame of the Cathedral (2026-12-24) the candle's bytes 10 and 60 give 1.0 and 6.0 times the squared colour, the
// torch's 10 and 30 give 1.0 and 3.0.
const PointUnit = 2.55;
function erLight(light, strength) {
  light.diffuseMultiplier = anyValueMult(PointUnit * strength, light.diffuseMultiplier);
  light.specularMultiplier = anyValueMult(PointUnit * strength, light.specularMultiplier);
  if (!light.separateSpecular) {
    // One colour and strength for both: the highlight gets its own, so that it can be turned down alone.
    light.separateSpecular = true;
    light.specularColor = light.diffuseColor;
    light.specularMultiplier = light.diffuseMultiplier;
  }
  light.specularMultiplier = anyValueMult(largest(light.unk_ds3_p2_0) < SoftBelow ? SoftShine : NarrowShine, light.specularMultiplier);
  light.adaptationExponent = 0;
  light.unk_ds3_p2_0 = anyValueMult(SourceSize, light.radius);
  light.volumeDensity = 0;
}

// A DS3 spot light takes the point lights' strength. DS3's effects carry two, f845210 and f845211: the windows at the end
// of Friede's hall in the Painted World (SFX regions "spotボスエリアの窓", a cone 48 m long, 40 by 52 degrees, pale blue
// 0.63 0.83 0.96, strength 6). In DS3 they draw the light shafts from the window and the bright patch on the floor under
// them (2026-11-20 playtest: "missing the light shaft from the window", "I cant see the ground like i should in ds3"), so
// they keep Elden Ring's glow in the air (volume density 0.5). A spot light has no source size to set.
function erSpot(light, strength) {
  light.diffuseMultiplier = anyValueMult(strength, light.diffuseMultiplier);
  light.specularMultiplier = anyValueMult(strength, light.specularMultiplier);
  light.adaptationExponent = 0;
  light.volumeDensity = 0.5;
}

// For the self-tests: a small DS3 effect that draws one billboard with a texture and, with child > 0, plays another
// effect. With sound > 0 the billboard's node holds that sound (action 75 with its flag set).
export function sample(id, child, texture, sound = 0, blendMode = BlendMode.Normal) {
  const fxr = new FXR(id);
  const actions = [new BillboardEx({ texture, blendMode })];
  if (sound > 0) actions.push(new NodeSound({ sound, unk_ds3_f1_2: true }));
  fxr.root.nodes.push(new BasicNode(actions));
  if (child > 0) fxr.root.nodes.push(new ProxyNode(child));
  return new Uint8Array(fxr.toArrayBuffer(Game.DarkSouls3));
}

// For the self-tests: the sounds a converted (Elden Ring) effect holds and all the sounds it plays.
export function soundsOfConverted(bytes) {
  const all = [...FXR.read(bytes, Game.EldenRing).root.walk()].flatMap(audios).filter(a => a.sound > 0);
  return JSON.stringify({ held: all.filter(a => a.unk_ds3_f1_2 === true).map(a => a.sound), sounds: all.map(a => a.sound) });
}

// For the self-tests and diagnostics: look() of an Elden Ring effect (a converted one, or one of the game's own).
export function lookOfElden(bytes) {
  return JSON.stringify(look(FXR.read(bytes, Game.EldenRing)));
}

// For the self-tests: a small DS3 effect that draws one additive billboard in a colour and, with light set, carries
// a point light of radius 3 with that falloff (unk_ds3_p2_0; half of DS3's lights have 0.01, the rest 1).
export function flameSample(id, texture, r, g, b, light, falloff = 1, shine = 1) {
  const fxr = new FXR(id);
  // A node draws one thing, so the light gets a node of its own.
  fxr.root.nodes.push(new BasicNode([new BillboardEx({ texture, blendMode: BlendMode.Add, color1: [r, g, b, 1] })]));
  // DS3 keeps the strengths in the colours' fourth values; one colour for both unless the highlight's is another.
  const lit = shine === 1 ? {} : { diffuseColor: [1, 1, 1, 1 / shine], specularColor: [1, 1, 1, 1], separateSpecular: true };
  if (light) fxr.root.nodes.push(new BasicNode([new PointLight({ radius: 3, unk_ds3_p2_0: falloff, ...lit })]));
  return new Uint8Array(fxr.toArrayBuffer(Game.DarkSouls3));
}

// For the self-tests: a small DS3 effect that carries one spot light as the windows of Friede's hall do (f845210).
export function spotSample(id) {
  const fxr = new FXR(id);
  fxr.root.nodes.push(new BasicNode([new SpotLight({
    diffuseColor: [0.63, 0.83, 0.96, 0.235], specularColor: [0.63, 0.83, 0.96, 0.118], diffuseMultiplier: 2.55, specularMultiplier: 2.55,
    near: 0.48, far: 48, radiusX: 40, radiusY: 52,
  })]));
  return new Uint8Array(fxr.toArrayBuffer(Game.DarkSouls3));
}

// For the self-tests: a DS3 effect as the program's light on the player (f000000300): one point light, 0.3 strong with a
// highlight of 0.1, in a node of its own at this place (none without one).
export function placedLightSample(id, at) {
  const fxr = new FXR(id);
  const light = new PointLight({ radius: 2.5, unk_ds3_p2_0: 1, separateSpecular: true,
    diffuseColor: [225 / 255, 1, 245 / 255, 3 / 255], specularColor: [225 / 255, 1, 245 / 255, 1 / 255] });
  fxr.root.nodes.push(new BasicNode(at ? [new StaticNodeTransform({ offset: at }), light] : [light]));
  return new Uint8Array(fxr.toArrayBuffer(Game.DarkSouls3));
}

// For the self-tests: where the first node of a converted (Elden Ring) effect hangs, or null.
export function placeOfConverted(bytes) {
  const at = FXR.read(bytes, Game.EldenRing).root.nodes[0].configs[0].nodeTransform;
  return JSON.stringify(at.offset ?? null);
}

// For the self-tests: the point and spot lights of a converted (Elden Ring) effect, with each value at its largest.
export function lightsOfConverted(bytes) {
  return JSON.stringify([...FXR.read(bytes, Game.EldenRing).root.walkActions()].filter(a => a instanceof PointLight || a instanceof SpotLight).map(a => ({
    kind: a instanceof SpotLight ? 'spot' : 'point',
    strength: largest(a.diffuseMultiplier), adaptation: a.adaptationExponent,
    falloff: a instanceof PointLight ? largest(a.unk_ds3_p2_0) : null,
    radius: a instanceof PointLight ? largest(a.radius) : largest(a.far), volume: a.volumeDensity,
    // The highlight's strength, on the scale of the light's.
    shine: a.separateSpecular ? largest(a.specularMultiplier) * colourOf(a.specularColor)[3] / colourOf(a.diffuseColor)[3] : null,
  })));
}

// The largest a scalar value gets: a number, a property's value or its largest keyframe.
function largest(value) {
  if (typeof value === 'number') return value;
  if (!value || typeof value !== 'object') return NaN;
  if (Array.isArray(value.keyframes) && value.keyframes.length > 0) return Math.max(...value.keyframes.map(k => largest(k.value)));
  return largest(value.value);
}

// For the self-tests: the lighting mode of each billboard of a converted (Elden Ring) effect.
export function lightingOfConverted(bytes) {
  return JSON.stringify([...FXR.read(bytes, Game.EldenRing).root.walkActions()].filter(a => a instanceof BillboardEx).map(a => a.lighting));
}

// For the self-tests: a DS3 effect with a billboard in each blend mode given, a heat shimmer, a blur and two models, all
// at strength 2.
export function strengthSample(id, texture, blendModesJson, model, model2) {
  const fxr = new FXR(id);
  const add = action => fxr.root.nodes.push(new BasicNode([action]));
  for (const blendMode of JSON.parse(blendModesJson)) add(new BillboardEx({ texture, blendMode, rgbMultiplier: 2 }));
  add(new Distortion({ rgbMultiplier: 2 }));
  add(new RadialBlur({ rgbMultiplier: 2 }));
  add(new Model({ model, rgbMultiplier: 2 }));
  add(new Model({ model: model2, rgbMultiplier: 2 }));
  return new Uint8Array(fxr.toArrayBuffer(Game.DarkSouls3));
}

// For the self-tests: the strengths of a converted (Elden Ring) effect's actions, in order.
export function strengthsOfConverted(bytes) {
  return JSON.stringify([...FXR.read(bytes, Game.EldenRing).root.walkActions()].filter(a => a && typeof a === 'object' && 'rgbMultiplier' in a).map(a => largest(a.rgbMultiplier)));
}
