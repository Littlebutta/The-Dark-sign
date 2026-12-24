// DarkSign porter adapter for @cccode/fxr: reads a DS3 effect, renumbers it and its resources, writes it for Elden Ring.
import { FXR, Game, ProxyNode, GenericNode, NodeType, Action, SFXReference, BasicNode, BillboardEx, NodeSound, BlendMode, PointLight, SpotLight, Distortion, RadialBlur, Model, WindForce, anyValueMult } from './fxr.js';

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
//        "litModels": DS3 models with lit materials only }
export function convert(bytes, newId, mapJson) {
  const map = JSON.parse(mapJson);
  const fxr = FXR.read(bytes, Game.DarkSouls3);
  const strength = map.strength?.[fxr.id] ?? map.strength?.all ?? 1;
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
      if (action instanceof PointLight) erLight(action, strength);
      else if (action instanceof SpotLight) erSpot(action, strength);
  // Before the models are renumbered: map.litModels has DS3's numbers.
  if (strength !== 1)
    for (const action of fxr.root.walkActions())
      if (glows(action, map.litModels ?? {}))
        action.rgbMultiplier = anyValueMult(strength, action.rgbMultiplier);
  for (const action of fxr.root.walkActions())
    if (action instanceof WindForce) wind(action);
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

// A DS3 point light (a weapon's glow, a spell, a candle) set up the way Elden Ring sets up its own. Measured on the
// games' files (2026-11-20): 673 point lights in 638 of DS3's 2,704 common and map effects, 2,979 in 2,621 of Elden
// Ring's 7,157. Converted as read, DS3's lights hardly lit anything in Elden Ring:
// - Strength: colour times multiplier is 1.25 at the median (0.31 to 5.0) for DS3's lights as the library converts
//   them (DS3 colour times 10), 12.8 (3.2 to 32) for Elden Ring's. Elden Ring's lights also have an adaptation
//   exponent of 1 (2,665 of them; 0.5 for 211): where the place is already bright the light is multiplied by 0.1, so
//   12.8 there is 1.28, DS3's own strength, and the full 12.8 lights dark places. DS3's lights have 0 and so were a
//   tenth of Elden Ring's in the dark, where an effect's light shows. Each light now takes 10 times DS3's strength
//   with an exponent of 1: as strong as in DS3 in daylight, as strong as Elden Ring's own at night and indoors.
// - Falloff (unk_ds3_p2_0; the fxr library documents it as the shape of the falloff: 0 or less switches the light
//   off, 1 is an ordinary falloff, below 1 the light fades out sooner, above 1 it stays nearly even out to its
//   radius). Half of DS3's lights (337) have 0.01, the rest 1. DS3 draws its 0.01 lights as small bright pools: the
//   bonfires (f000001010/1011/1012/1040, radius 3 to 6) light a ring of floor round the fire, the Cleansing
//   Chapel's wall torch (f000612311) a patch of wall round the torch, and the room around stays blue-grey. Elden
//   Ring reads the value differently (in-game measurement 2026-12-23, reports/effect-light-falloff on the reports
//   branch, 6 spots at 4 headings each against DS3's shots, player masked):
//   - 0.01 as written puts the light out: the same picture as all effect lights off, at every spot.
//   - A quarter of the radius (#234, after Elden Ring's own lights: 0.75 to 1.5 for the bonfires) spreads the light
//     almost evenly over its whole radius. Ten times DS3's strength then turns every wall and floor of a dark room
//     orange: Farron Keep's crypt red/green 1.34 against DS3's 0.88, Firelink 1.11 against 0.90. Over the 24 shots
//     the red/green gap to DS3 was 0.199 (lights off: 0.098).
//   - 0.25 gives DS3's shape: a small warm ring on the floor round each bonfire with the room blue-grey (Farron
//     1.11), a lit patch round the torch. Red/green gap 0.103 and blue/green 0.101 over the 24 shots, as close as
//     lights off (0.098, 0.103), with the pools still lit; 0.5 and 1 spread wider and warmer (0.128, 0.180).
//   So a DS3 light that fades out sooner than ordinary (DS3 value below 0.5) takes 0.25, and one with DS3's
//   ordinary falloff keeps DS3's value.
// - Volume density, the faint glow a light gives the air around it: 0.5 for 2,788 of Elden Ring's lights, 0 for all
//   of DS3's. Now 0.5 (0 changed nothing measurable in the same test).
// Colours, radius, flicker, shadows and fade times stay DS3's.
// The strength was set and measured where an effect's own is 0.87 of DS3's (EffectStrength.cs): 11.5 x 0.87 = 10. It
// doesn't follow the port's exposure: divided by 2^4.44 (full build of 24 Dec 2026) the torches lit nothing.
const LightStrength = 11.5;
const TightFalloff = 0.25;
function erLight(light, strength) {
  light.diffuseMultiplier = anyValueMult(LightStrength * strength, light.diffuseMultiplier);
  light.specularMultiplier = anyValueMult(LightStrength * strength, light.specularMultiplier);
  light.adaptationExponent = 1;
  const falloff = largest(light.unk_ds3_p2_0 ?? 1);
  if (!(falloff >= 0.5))
    light.unk_ds3_p2_0 = TightFalloff;
  light.volumeDensity = 0.5;
}

// A DS3 spot light set up the way erLight sets up the point lights: 10 times DS3's strength with Elden Ring's
// daylight dimming (adaptation 1) and the faint glow in the air (volume density 0.5) Elden Ring gives its lights.
// DS3's effects carry two spot lights, f845210 and f845211: the windows at the end of Friede's hall in the Painted
// World (SFX regions "spotボスエリアの窓", a cone 48 m long, 40 by 52 degrees, pale blue 0.63 0.83 0.96, strength
// 2.55 as converted). In DS3 they draw the light shafts from the window and the bright patch on the floor under them
// (2026-11-20 playtest: "missing the light shaft from the window", "I cant see the ground like i should in ds3").
// Converted as read, they had a tenth of an Elden Ring light's strength in the dark and no volume density, so Elden
// Ring drew neither the shaft (the lit air inside the cone) nor the patch. A spot light has no falloff value to set.
function erSpot(light, strength) {
  light.diffuseMultiplier = anyValueMult(LightStrength * strength, light.diffuseMultiplier);
  light.specularMultiplier = anyValueMult(LightStrength * strength, light.specularMultiplier);
  light.adaptationExponent = 1;
  light.volumeDensity = 0.5;
}

// A wind (the map's wind boxes, a weapon art that flattens the grass). Its fields keep their names in the library, but
// Elden Ring put one more in the middle and a gust at the end, so as read every number behind it landed one place off:
// embers and snow were blown at the plants' strength (0.15 of DS3's), cloth at the least gust's, plants at the full gust's.
// What each means was read from both games' programs and plant shaders (2026-12-24):
//                     DS3 field            Elden Ring field
//   particles         unk_ds3_f1_44        forceMultiplier
//   cloth             unk_ds3_f1_45        unk_ds3_f1_47
//   plants            forceMultiplier      unk_ds3_f1_48
//   two thousandths   unk_ds3_f1_40, _41   unk_ds3_f1_44, _45
// (which of the first two is particles and which cloth is taken from their order; plants are proven in both.)
//
// Plants: DS3 bends one by F * E(t) * (sin(...) + 10 * its painted bend), F = plants * |(mean, min)| / 30, mean and min of the
// wind's random range; E swells and falls between unk_ds3_f1_47 and _48 every 2262 / unk_ds3_f1_49 seconds and 2262 /
// unk_ds3_f1_50 metres. Its clock gains 1/30 s with each picture, so at 60 a second it runs twice as fast.
// Elden Ring bends one by S * m * (sin(2 pi / P * (t - along)) + A) + env(t) * g * (sin(2 pi / G * (v t - along)) + a):
// S the wind's random strength, m unk_ds3_f1_48, P unk_ds3_f1_40, A unk_ds3_f1_41, g unk_sdt_f1_56, a _57, v _54, G _55, and env
// climbs for _58 seconds, falls for unk_ds3_f1_49 and rests for unk_ds3_f1_50.
// So the first part carries DS3's least wind, always there, and the gust what swells above it. The strength and the lean
// are shared with the plants' levers (MapWind.cs: WindStrength, Lean); the sway's period is that of DS3's usual leaf
// (its painted speed 0.29).
const WindStrength = 48;
const Lean = 4;
const LeafPeriod = 2 * Math.PI / (20 * 0.29);
function wind(w) {
  const [particles, cloth, plants] = [w.unk_ds3_f1_44, w.unk_ds3_f1_45, w.forceMultiplier];
  const [least, most, time, distance] = [w.unk_ds3_f1_47, w.unk_ds3_f1_48, w.unk_ds3_f1_49, w.unk_ds3_f1_50];
  const [thousandth1, thousandth2] = [w.unk_ds3_f1_40, w.unk_ds3_f1_41];
  const mean = (w.forceRandomMultiplierMin + w.forceRandomMultiplierMax) / 2;
  const force = WindStrength * plants * Math.hypot(mean, w.forceRandomMultiplierMin) / 30;
  w.forceMultiplier = particles;
  w.unk_ds3_f1_47 = cloth;
  w.unk_ds3_f1_44 = thousandth1;
  w.unk_ds3_f1_45 = thousandth2;
  w.unk_ds3_f1_40 = LeafPeriod;
  w.unk_ds3_f1_41 = Lean;
  w.unk_ds3_f1_42 = 0;
  // DS3's gust, four numbers that Elden Ring no longer reads as one.
  w.unk_sdt_f1_49 = w.unk_sdt_f1_50 = w.unk_sdt_f1_51 = w.unk_sdt_f1_52 = 0;
  // A wind that blows along its own direction; the rest blow out from their middle, which Elden Ring makes ten times as
  // strong for plants, and without a gust.
  const along = w.unk_ds3_f1_31 === 0 || w.unk_ds3_f1_31 === 3;
  w.unk_ds3_f1_48 = mean > 0 ? force * (along ? least : most / 10) / mean : 0;
  const speed = distance > 0 ? 2 * time / distance : 0;
  const gust = along && most > least && time > 0 && speed > 0;
  w.unk_sdt_f1_54 = gust ? speed : 0;
  w.unk_sdt_f1_55 = gust ? speed * LeafPeriod : 0;
  w.unk_sdt_f1_56 = gust ? force * (most - least) : 0;
  w.unk_sdt_f1_57 = gust ? Lean : 0;
  const half = gust ? 2262 / time / 4 : 1;
  w.unk_sdt_f1_58 = half;
  w.unk_ds3_f1_49 = half;
  w.unk_ds3_f1_50 = 0;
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
export function flameSample(id, texture, r, g, b, light, falloff = 1) {
  const fxr = new FXR(id);
  // A node draws one thing, so the light gets a node of its own.
  fxr.root.nodes.push(new BasicNode([new BillboardEx({ texture, blendMode: BlendMode.Add, color1: [r, g, b, 1] })]));
  if (light) fxr.root.nodes.push(new BasicNode([new PointLight({ radius: 3, unk_ds3_p2_0: falloff })]));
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

// For the self-tests: the point and spot lights of a converted (Elden Ring) effect, with each value at its largest.
export function lightsOfConverted(bytes) {
  return JSON.stringify([...FXR.read(bytes, Game.EldenRing).root.walkActions()].filter(a => a instanceof PointLight || a instanceof SpotLight).map(a => ({
    kind: a instanceof SpotLight ? 'spot' : 'point',
    strength: largest(a.diffuseMultiplier), adaptation: a.adaptationExponent,
    falloff: a instanceof PointLight ? largest(a.unk_ds3_p2_0) : null,
    radius: a instanceof PointLight ? largest(a.radius) : largest(a.far), volume: a.volumeDensity,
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

// For the self-tests: DS3's middling map wind (f000800081's numbers), and the numbers of a converted (Elden Ring) effect's
// winds by their real place in the action: 45 to 47 (particles, cloth, plants), 40 to 44, 49 to 52, 54 to 60.
export function windSample(id) {
  const fxr = new FXR(id);
  fxr.root.nodes.push(new BasicNode([new WindForce({
    force: 1, shape: 2, boxSize: [50, 50, 50], forceRandomMultiplierMin: 2, forceRandomMultiplierMax: 5, unk_ds3_f1_40: 0.5, unk_ds3_f1_41: 0.1,
    unk_ds3_f1_42: 0.001, unk_ds3_f1_44: 1, unk_ds3_f1_45: 3, forceMultiplier: 0.15, unk_ds3_f1_47: 0.2, unk_ds3_f1_48: 1.2, unk_ds3_f1_49: 120, unk_ds3_f1_50: 90,
  })]));
  return new Uint8Array(fxr.toArrayBuffer(Game.DarkSouls3));
}
export function windsOfConverted(bytes) {
  return JSON.stringify([...FXR.read(bytes, Game.EldenRing).root.walkActions()].filter(a => a instanceof WindForce).map(w => [
    w.forceMultiplier, w.unk_ds3_f1_47, w.unk_ds3_f1_48, w.unk_ds3_f1_40, w.unk_ds3_f1_41, w.unk_ds3_f1_42, w.unk_ds3_f1_44, w.unk_ds3_f1_45,
    w.unk_sdt_f1_49, w.unk_sdt_f1_50, w.unk_sdt_f1_51, w.unk_sdt_f1_52,
    w.unk_sdt_f1_54, w.unk_sdt_f1_55, w.unk_sdt_f1_56, w.unk_sdt_f1_57, w.unk_sdt_f1_58, w.unk_ds3_f1_49, w.unk_ds3_f1_50]));
}
