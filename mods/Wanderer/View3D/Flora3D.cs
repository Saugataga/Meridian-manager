using Cultivation.Sim.Worlds;
using Godot;
using Wanderer.Core;

namespace Wanderer.View3D;

/// <summary>
/// The land's growth and stones, built in code in the manner of a blue-green (qinglü) landscape scroll: canopies
/// are stacked flat "brush dots" (faceted lenses), Huangshan pines hold flat cloud pads on crooked trunks, willows
/// hang in strips, bamboo is a clump of leaning jointed culms with fans of sharp blades, and the karst towers bulge
/// and lean like the Guilin peaks. Every kind is one unit mesh, origin at its foot on the ground, in metres
/// (a person is 1.7 m); <see cref="Scale"/> sizes an instance. UV.x is wind sway, UV.y night glow.
/// Budgets: trees about 150 triangles or fewer, shrubs and stones about 60, ground clutter 24.
/// </summary>
internal static class Flora3D
{
    public enum K
    {
        // Trees.
        Broadleaf, BroadleafB, BroadleafDark, Camphor, Banyan, Maple, MapleB, Ginkgo, Blossom, BlossomWhite, Plum,
        Willow, WillowB, Pine, PineB, RidgePine, UmbrellaPine, Cypress, CypressB, Spruce, SnowSpruce, SnowSpruceB,
        DeadTree, DeadTreeB, SpiritTree, SpiritTreeB, Tamarisk, Saxaul, MarshTree, Mangrove, Bamboo, BambooB,

        // Shrubs, stones and oddities.
        Bush, BushB, Azalea, Stump, Rock, RockB, RockC, ScholarRock, RedRock, Crystal, Spike, SpikeB, Bones,

        // Landforms.
        Pillar, KarstHill,

        // Ground clutter (near the camera only).
        Grass, GrassDry, Flowers, FlowersGold, FlowersWhite, Fern, Lingzhi, SpiritHerb, NetherHerb, LotusLeaf, Lotus,
        Reeds, Pebbles, Leaves, RedEarth, Embers,

        Count,
    }

    // ---------------------------------------------------------------------------------------------------------
    // Palette: qinglü mineral greens and blues over ochre and umber, with the season accents (art bible 7).

    private static Color Hex(uint c) => Palette.Hex(c);

    private static readonly Color
        Bark = Hex(0x6e5238), BarkDark = Hex(0x4a3424), PineBark = Hex(0x5a4436), InkBark = Hex(0x2e2622),
        DeadBark = Hex(0x6e645a), DeadDark = Hex(0x4e4640), Charcoal = Hex(0x2a2420), SpiritBark = Hex(0xd8e0d4),
        Malachite = Hex(0x4f8f6e), MalachiteLight = Hex(0x7fb38e), DeepAzurite = Hex(0x24476e),
        LeafMid = Hex(0x4f8a4e), LeafFresh = Hex(0x6aa84e), LeafDeep = Hex(0x3f7a44), LeafBlue = Hex(0x35675e),
        Needle = Hex(0x2f5a48), NeedleLight = Hex(0x3f6e56), NeedleInk = Hex(0x2a3a33), CypressGreen = Hex(0x2a5a4a),
        SpruceGreen = Hex(0x2f5a44), SnowNeedle = Hex(0x2f4a40), Snow = Hex(0xeef0f4),
        MapleRed = Hex(0xc2452d), MapleOrange = Hex(0xd0703a), Larch = Hex(0xd0903a), GinkgoGold = Hex(0xe2b33c),
        Peach = Hex(0xf2b8c6), PeachDeep = Hex(0xe89ab0), Pearl = Hex(0xf6eef0), PlumRed = Hex(0xc23a3a), PlumPink = Hex(0xd85a6a),
        WillowGreen = Hex(0x7aa07a), WillowFresh = Hex(0x8ab86e), MarshGreen = Hex(0x5e6e4a), Moss = Hex(0x8a9a7a),
        Jade = Hex(0x6fe0c0), Limestone = Hex(0x9a9a92), LimeDark = Hex(0x7a7f7e), StoneGrey = Hex(0x8a847a),
        Taihu = Hex(0xa9b0ae), Ember = Hex(0xff6a2a), BoneWhite = Hex(0xd8d0b8), Ochre = Hex(0xb89a6a);

    // ---------------------------------------------------------------------------------------------------------
    // Building.

    /// <summary>The mesh of a kind at unit scale, origin at its foot on the ground.</summary>
    public static Mesh3D Build(K k)
    {
        var m = new Mesh3D();
        switch (k)
        {
            case K.Broadleaf: BrushTreeA(m); break;
            case K.BroadleafB: BrushTreeB(m); break;
            case K.BroadleafDark: BrushTreeDark(m); break;
            case K.Camphor: Camphor(m, false); break;
            case K.Banyan: Camphor(m, true); break;
            case K.Maple: Maple(m, false); break;
            case K.MapleB: Maple(m, true); break;
            case K.Ginkgo: Ginkgo(m); break;
            case K.Blossom: Blossom(m, false); break;
            case K.BlossomWhite: Blossom(m, true); break;
            case K.Plum: Plum(m); break;
            case K.Willow: Willow(m, false); break;
            case K.WillowB: Willow(m, true); break;
            case K.Pine: PineA(m); break;
            case K.PineB: PineB(m); break;
            case K.RidgePine: RidgePine(m); break;
            case K.UmbrellaPine: UmbrellaPine(m); break;
            case K.Cypress: Cypress(m); break;
            case K.CypressB: CypressB(m); break;
            case K.Spruce: Spruce(m, false, false); break;
            case K.SnowSpruce: Spruce(m, true, false); break;
            case K.SnowSpruceB: Spruce(m, true, true); break;
            case K.DeadTree: DeadTree(m); break;
            case K.DeadTreeB: DeadTreeB(m); break;
            case K.SpiritTree: SpiritTree(m); break;
            case K.SpiritTreeB: SpiritTreeB(m); break;
            case K.Tamarisk: Tamarisk(m); break;
            case K.Saxaul: Saxaul(m); break;
            case K.MarshTree: MarshTree(m); break;
            case K.Mangrove: Mangrove(m); break;
            case K.Bamboo: Bamboo(m, 5, 4, 7.5f, 10.5f, MalachiteLight, LeafFresh.Darkened(0.05f), 301); break;
            case K.BambooB: Bamboo(m, 6, 3, 8.5f, 12.5f, Hex(0x5f9a6e), LeafDeep.Lightened(0.05f), 331); break;

            case K.Bush: Bush(m); break;
            case K.BushB: BushB(m); break;
            case K.Azalea: Azalea(m); break;
            case K.Stump: Stump(m); break;
            case K.Rock:
                Stone(m, V(0, 0, 0), 1.2f, 1.4f, 6, StoneGrey, 401, moss: Malachite);
                Stone(m, V(1.5f, 0, 0.7f), 0.6f, 0.6f, 5, StoneGrey.Darkened(0.06f), 402, moss: Malachite);
                break;
            case K.RockB:
                Stone(m, V(-0.4f, 0, 0), 0.7f, 2.6f, 5, Hex(0x8a8a84), 411, lean: V(-0.5f, 0, 0.1f), moss: Malachite);
                Stone(m, V(0.6f, 0, 0.2f), 0.6f, 1.9f, 5, Hex(0x7e7c76), 412, lean: V(0.45f, 0, -0.1f));
                break;
            case K.RockC:
                Stone(m, V(0, 0, 0), 1.5f, 0.55f, 5, Hex(0x948e82), 421, moss: Malachite);
                Stone(m, V(1.2f, 0, -0.9f), 0.8f, 0.75f, 4, Hex(0x847e74), 422, lean: V(0.15f, 0, 0));
                Stone(m, V(-1.3f, 0, 0.8f), 0.35f, 0.3f, 4, Hex(0x9a948a), 423);
                break;
            case K.ScholarRock: ScholarRock(m); break;
            case K.RedRock:
                Stone(m, V(0, 0, 0), 1.3f, 1.8f, 6, Hex(0x6a2a22), 431, lean: V(0.3f, 0, 0), glowFrac: 0.2f);
                Stone(m, V(1.4f, 0, 0.6f), 0.6f, 1.1f, 5, Hex(0x4a2020), 432, lean: V(0.2f, 0, 0.2f), glowFrac: 0.2f);
                break;
            case K.Crystal:
            {
                var rnd = new Random(5);
                Stone(m, V(0, 0, 0), 0.9f, 0.4f, 5, Hex(0x5a6470), 441);
                for (int i = 0; i < 5; i++)
                {
                    float a = i * 2.4f, d = i == 0 ? 0 : 0.5f + 0.2f * i;
                    Kit3D.Shard(m, V(MathF.Cos(a) * d, -0.2f, MathF.Sin(a) * d), 3.2f - i * 0.45f, i == 2 ? Kit3D.Crystal : Hex(0x5ae0b8), rnd);
                }
                break;
            }
            case K.Spike: Spike(m); break;
            case K.SpikeB: SpikeB(m); break;
            case K.Bones: Bones(m); break;

            case K.Pillar: Pillar(m); break;
            case K.KarstHill: KarstHill(m); break;

            case K.Grass: Tuft(m, Vector3.Zero, 8, 0.55f, 0.05f, 0.45f, Hex(0x6f9a52), Hex(0x8fae5e), 601, 0.7f); break;
            case K.GrassDry:
                Tuft(m, Vector3.Zero, 6, 1.0f, 0.05f, 0.35f, Hex(0xb8a868), Hex(0xc8b478), 611, 0.8f);
                Blade2(m, V(-0.03f, 0.75f, 0), V(0.03f, 0.75f, 0), V(0.12f, 1.35f, 0.05f), Hex(0xe8dcc0), 0.9f);
                Blade2(m, V(0.1f, 0.7f, 0.05f), V(0.12f, 0.7f, 0.1f), V(-0.05f, 1.25f, 0.2f), Hex(0xe0d4b0), 0.9f);
                break;
            case K.Flowers: Flowers(m, PlumPink, Hex(0xd0453a), 621); break;
            case K.FlowersGold: Flowers(m, Hex(0xe6c94a), Hex(0xf0d870), 631); break;
            case K.FlowersWhite: Flowers(m, Pearl, Hex(0x8fa8e0), 641); break;
            case K.Fern: Fern(m); break;
            case K.Lingzhi: Lingzhi(m); break;
            case K.SpiritHerb:
                Tuft(m, Vector3.Zero, 5, 0.45f, 0.05f, 0.5f, Hex(0x5fb88e), Hex(0x4fa07e), 651, 0.6f, glow: 0.2f);
                Orb(m, V(0, 0.42f, 0), 0.1f, 0.16f, Hex(0x9ff0d8), 1f);
                break;
            case K.NetherHerb:
                Tuft(m, Vector3.Zero, 5, 0.5f, 0.05f, 0.8f, Hex(0x5a6a4a), Hex(0x6e5f86), 661, 0.5f);
                Orb(m, V(0.05f, 0.35f, 0), 0.11f, 0.15f, Hex(0xb48cff), 0.8f);
                break;
            case K.LotusLeaf:
                LotusPad(m, V(0, 0, 0), 0.75f, Hex(0x4f8f5e), 671);
                LotusPad(m, V(1.0f, 0, 0.5f), 0.55f, Hex(0x5f9a5e), 672);
                LotusPad(m, V(-0.6f, 0, 0.9f), 0.45f, Hex(0x4f8a6e), 673);
                LotusPad(m, V(0.3f, 0, -1.0f), 0.6f, Hex(0x6aa84e).Darkened(0.08f), 674);
                break;
            case K.Lotus: Lotus(m); break;
            case K.Reeds: Reeds(m); break;
            case K.Pebbles:
                for (int i = 0; i < 4; i++)
                {
                    float a = i * 2.2f, d = i == 0 ? 0 : 0.35f + 0.15f * i;
                    Pebble(m, V(MathF.Cos(a) * d, 0, MathF.Sin(a) * d), 0.3f - i * 0.04f, 0.18f - i * 0.02f, Vary(Hex(0x8e887e), 681, i, 0.12f), 681 + i);
                }
                break;
            case K.Leaves: Leaves(m); break;
            case K.RedEarth:
                Pebble(m, V(0, 0, 0), 0.45f, 0.22f, Hex(0xa8553a), 691);
                Pebble(m, V(0.5f, 0, 0.3f), 0.3f, 0.14f, Hex(0xb86a42), 692);
                Tuft(m, V(-0.2f, 0, 0.35f), 4, 0.4f, 0.04f, 0.5f, Ochre, Hex(0xa08a5a), 693, 0.6f);
                break;
            case K.Embers:
                for (int i = 0; i < 4; i++)
                {
                    float a = i * 2.5f, d = i == 0 ? 0 : 0.3f + 0.2f * i;
                    Pebble(m, V(MathF.Cos(a) * d, 0, MathF.Sin(a) * d), 0.28f - i * 0.04f, 0.2f, Charcoal, 701 + i, glowFace: i % 2 == 0);
                }
                m.TriFacing(V(0.2f, 0.03f, 0.1f), V(0.6f, 0.03f, 0.2f), V(0.4f, 0.03f, -0.2f), Vector3.Up, Ember, 0, 1f);
                m.TriFacing(V(-0.5f, 0.03f, -0.1f), V(-0.2f, 0.03f, -0.4f), V(-0.1f, 0.03f, 0.1f), Vector3.Up, Ember.Darkened(0.2f), 0, 0.8f);
                break;
        }
        return m;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Trees.

    /// <summary>The brush-dot tree: three tiers of flat faceted dots on a forked trunk, deep below and fresh above.</summary>
    private static void BrushTreeA(Mesh3D m)
    {
        Path(m, new[] { V(0, -0.3f, 0), V(0.3f, 2.6f, 0.1f), V(0.1f, 5.2f, 0.4f) }, new[] { 0.4f, 0.3f, 0.2f }, 5, Bark, 11, 0.03f);
        Limb(m, V(0.3f, 3.4f, 0.1f), V(1.9f, 5.6f, 0.7f), 0.15f, 0.06f, 4, Bark, 0.1f, 12);
        Limb(m, V(0.2f, 4.0f, 0.2f), V(-1.6f, 6.3f, -0.6f), 0.14f, 0.05f, 4, Bark, 0.1f, 13);
        Tier(m, V(0.2f, 6.1f, 0.2f), 3.4f, 0.9f, 0.45f, 7, Malachite.Darkened(0.12f), 21, 0.45f);
        Tier(m, V(2.0f, 6.9f, 0.8f), 2.2f, 0.75f, 0.4f, 7, LeafMid, 22, 0.55f);
        Tier(m, V(-1.7f, 7.3f, -0.7f), 2.3f, 0.75f, 0.4f, 7, LeafMid.Lightened(0.03f), 23, 0.55f);
        Tier(m, V(0.3f, 8.3f, 0.1f), 2.1f, 0.8f, 0.4f, 6, LeafFresh.Darkened(0.08f), 24, 0.65f);
        Tier(m, V(0.9f, 9.3f, -0.3f), 1.2f, 0.6f, 0.3f, 5, LeafFresh, 25, 0.75f);
    }

    /// <summary>The pagoda tree: four plates stacked on a straight trunk, each shifted, narrowing upward.</summary>
    private static void BrushTreeB(Mesh3D m)
    {
        Path(m, new[] { V(0, -0.3f, 0), V(-0.2f, 3f, 0.1f), V(0.1f, 6.2f, 0) }, new[] { 0.38f, 0.28f, 0.16f }, 5, Bark, 31, 0.03f);
        Tier(m, V(0.4f, 4.5f, 0.2f), 3.3f, 0.7f, 0.4f, 7, LeafDeep, 32, 0.4f);
        Tier(m, V(-0.5f, 5.9f, -0.3f), 2.8f, 0.7f, 0.35f, 7, LeafMid, 33, 0.5f);
        Tier(m, V(0.4f, 7.2f, 0.3f), 2.1f, 0.6f, 0.3f, 7, LeafFresh.Darkened(0.06f), 34, 0.6f);
        Tier(m, V(-0.1f, 8.3f, 0), 1.3f, 0.6f, 0.3f, 6, LeafFresh, 35, 0.7f);
        Tier(m, V(2.4f, 5.4f, -1.0f), 1.4f, 0.45f, 0.3f, 6, LeafMid.Darkened(0.04f), 36, 0.5f);
    }

    /// <summary>A tall azurite-green tree: a column of close, narrow dots (the dark ink trees of a scroll's middle ground).</summary>
    private static void BrushTreeDark(Mesh3D m)
    {
        Path(m, new[] { V(0, -0.3f, 0), V(0.2f, 3.5f, 0), V(0, 7f, 0.1f) }, new[] { 0.36f, 0.26f, 0.14f }, 5, BarkDark, 41, 0.03f);
        Tier(m, V(0, 4.6f, 0), 2.3f, 0.8f, 0.5f, 7, LeafBlue.Darkened(0.06f), 42, 0.4f);
        Tier(m, V(0.3f, 6.2f, 0.2f), 2.5f, 0.8f, 0.4f, 7, LeafBlue, 43, 0.5f);
        Tier(m, V(-0.3f, 7.7f, -0.1f), 2.1f, 0.8f, 0.4f, 7, LeafBlue.Lightened(0.04f), 44, 0.55f);
        Tier(m, V(0.1f, 9.1f, 0.1f), 1.6f, 0.7f, 0.35f, 6, Malachite.Darkened(0.05f), 45, 0.65f);
        Tier(m, V(0, 10.3f, 0), 0.9f, 0.7f, 0.3f, 5, Malachite, 46, 0.75f);
    }

    /// <summary>Camphor (or banyan): a thick short bole parting into limbs under a broad, flat, tiered crown; the banyan drops aerial roots.</summary>
    private static void Camphor(Mesh3D m, bool banyan)
    {
        Color leaf = banyan ? Hex(0x35674a) : LeafDeep, bark = banyan ? Hex(0x6a5e4e) : Bark;
        Path(m, new[] { V(0, -0.3f, 0), V(0.2f, 1.4f, 0), V(0, 2.8f, 0.1f) }, new[] { 0.85f, 0.7f, 0.55f }, 5, bark, 51, 0.02f);
        Limb(m, V(0, 2.6f, 0), V(3.0f, 5.6f, 0.6f), 0.4f, 0.15f, 4, bark, 0.06f, 52);
        Limb(m, V(0, 2.6f, 0), V(-2.6f, 5.4f, 1.2f), 0.4f, 0.15f, 4, bark, 0.06f, 53);
        Limb(m, V(0, 2.6f, 0), V(0.2f, 6.0f, -2.6f), 0.38f, 0.14f, 4, bark, 0.06f, 54);
        float spread = banyan ? 6.5f : 5.5f;
        Tier(m, V(0, 7.0f, 0), spread, 1.3f, 0.7f, 9, leaf, 55, 0.35f);
        int sats = banyan ? 3 : 4;
        for (int i = 0; i < sats; i++)
        {
            float a = i * Mathf.Tau / sats + 0.4f;
            Tier(m, V(MathF.Cos(a) * 3.8f, 6.2f + (i % 2) * 1.1f, MathF.Sin(a) * 3.8f), 2.6f, 0.8f, 0.5f, 7, Vary(leaf.Lightened(0.05f), 56, i, 0.08f), 57 + i, 0.5f);
        }
        Tier(m, V(0.4f, 8.3f, -0.3f), banyan ? 2.4f : 3.0f, 0.9f, 0.4f, 7, leaf.Lightened(0.1f), 62, 0.6f);
        if (banyan)
            for (int i = 0; i < 5; i++)
            {
                float a = i * 1.3f + 0.2f, d = 2.2f + 1.4f * H(63, i);
                var top = V(MathF.Cos(a) * d, 6.3f, MathF.Sin(a) * d);
                Limb(m, top + V(0, -0.2f, 0), V(top.X * 1.05f, -0.2f, top.Z * 1.05f), 0.07f, 0.1f, 3, bark.Lightened(0.08f), 0.05f, 64 + i);
            }
    }

    /// <summary>Maple: star-cut tiers (the leaf's points in the silhouette), red, or orange-gold for the second form.</summary>
    private static void Maple(Mesh3D m, bool b)
    {
        Path(m, new[] { V(0, -0.3f, 0), V(0.5f, 2.2f, 0.1f), V(0.1f, 4.4f, 0.3f) }, new[] { 0.34f, 0.26f, 0.16f }, 4, BarkDark, 71, 0.03f);
        Limb(m, V(0.4f, 2.8f, 0.1f), V(2.2f, 4.8f, -0.5f), 0.14f, 0.05f, 4, BarkDark, 0.1f, 72);
        Limb(m, V(0.2f, 3.4f, 0.2f), V(-1.8f, 5.2f, 0.8f), 0.13f, 0.05f, 4, BarkDark, 0.1f, 73);
        if (!b)
        {
            Tier(m, V(0.2f, 5.2f, 0.2f), 3.2f, 0.8f, 0.45f, 6, MapleRed.Darkened(0.12f), 74, 0.5f, star: 0.3f);
            Tier(m, V(2.0f, 5.9f, -0.4f), 1.9f, 0.6f, 0.35f, 6, MapleRed, 75, 0.6f, star: 0.3f);
            Tier(m, V(-1.5f, 6.4f, 0.7f), 2.0f, 0.65f, 0.35f, 6, MapleRed.Lightened(0.04f), 76, 0.6f, star: 0.3f);
            Tier(m, V(0.2f, 7.2f, 0), 1.7f, 0.7f, 0.35f, 6, MapleOrange, 77, 0.7f, star: 0.3f);
        }
        else
        {
            Tier(m, V(0, 5.0f, 0), 3.8f, 0.8f, 0.4f, 7, Larch.Darkened(0.08f), 78, 0.5f, star: 0.28f);
            Tier(m, V(0.4f, 6.3f, 0.2f), 2.7f, 0.7f, 0.35f, 6, MapleOrange, 79, 0.6f, star: 0.3f);
            Tier(m, V(-0.2f, 7.3f, -0.1f), 1.5f, 0.6f, 0.3f, 6, MapleRed.Lightened(0.05f), 80, 0.7f, star: 0.3f);
        }
    }

    /// <summary>Ginkgo: a straight bole wearing a cone of gold fan-plates.</summary>
    private static void Ginkgo(Mesh3D m)
    {
        Path(m, new[] { V(0, -0.3f, 0), V(0.1f, 4f, 0), V(0, 8.8f, 0.1f) }, new[] { 0.4f, 0.28f, 0.1f }, 5, Hex(0x6a5848), 81, 0.03f);
        float[] ys = { 3.4f, 4.9f, 6.3f, 7.6f, 8.8f }, rs = { 3.0f, 2.6f, 2.1f, 1.5f, 0.85f };
        for (int i = 0; i < ys.Length; i++)
        {
            Color c = i % 2 == 0 ? GinkgoGold : GinkgoGold.Lightened(0.08f);
            if (i == 0)
                c = Hex(0xd8a030);
            Tier(m, V((i % 2 * 2 - 1) * 0.25f, ys[i], (H(82, i) - 0.5f) * 0.4f), rs[i], 0.6f, 0.3f, 6, c, 83 + i, 0.5f + i * 0.08f);
        }
    }

    /// <summary>Peach (pink) or pear-white blossom: a low crooked fork crowned with soft round blossom dots.</summary>
    private static void Blossom(Mesh3D m, bool white)
    {
        Color a = white ? Pearl : Peach, b = white ? Hex(0xf2dce2) : PeachDeep, c = white ? Hex(0xe8f0e8) : Hex(0xf6d0da);
        Path(m, new[] { V(0, -0.3f, 0), V(0.4f, 1.6f, 0), V(0.2f, 2.4f, 0.2f) }, new[] { 0.32f, 0.26f, 0.2f }, 5, BarkDark, 91, 0.03f);
        Vector3 f = V(0.2f, 2.3f, 0.2f);
        Vector3[] ends = { V(1.9f, 3.6f, 0.4f), V(-1.5f, 3.8f, 0.9f), V(0.2f, 4.1f, -1.5f) };
        for (int i = 0; i < ends.Length; i++)
            Limb(m, f, ends[i], 0.16f, 0.06f, 4, BarkDark, 0.08f, 92 + i);
        Tier(m, V(1.9f, 4.1f, 0.4f), 1.7f, 0.7f, 0.4f, 6, a, 95, 0.55f);
        Tier(m, V(-1.5f, 4.3f, 0.9f), 1.6f, 0.7f, 0.4f, 6, b, 96, 0.55f);
        Tier(m, V(0.2f, 4.6f, -1.5f), 1.6f, 0.7f, 0.4f, 6, a.Darkened(0.04f), 97, 0.55f);
        Tier(m, V(0.3f, 5.3f, 0.1f), 1.8f, 0.8f, 0.4f, 6, c, 98, 0.65f);
        Tier(m, V(-0.4f, 4.4f, -0.6f), 1.1f, 0.5f, 0.3f, 6, b, 99, 0.6f);
        Tier(m, V(1.0f, 5.9f, 0.4f), 0.9f, 0.5f, 0.25f, 5, Pearl, 100, 0.7f);
        if (!white)
            Tier(m, V(-0.6f, 2.0f, 1.2f), 0.6f, 0.25f, 0.2f, 5, LeafFresh, 101, 0.3f);
    }

    /// <summary>Plum: crooked ink-dark zigzag branches, sparse knots of red and pink bloom (the scholar's winter plum).</summary>
    private static void Plum(Mesh3D m)
    {
        Path(m, new[] { V(0, -0.3f, 0), V(0.6f, 1.2f, 0.1f), V(-0.1f, 2.4f, 0.2f), V(0.5f, 3.4f, 0) }, new[] { 0.3f, 0.24f, 0.17f, 0.1f }, 4, InkBark, 111, 0.03f);
        Vector3[][] br =
        {
            new[] { V(0.6f, 1.3f, 0.1f), V(1.6f, 1.8f, 0.6f), V(2.0f, 3.0f, 0.3f) },
            new[] { V(-0.1f, 2.3f, 0.2f), V(-1.3f, 2.6f, -0.2f), V(-1.7f, 3.8f, 0.4f) },
            new[] { V(0.4f, 3.2f, 0), V(1.0f, 4.0f, -0.9f), V(0.5f, 4.9f, -1.3f) },
            new[] { V(0.2f, 2.8f, 0.1f), V(-0.4f, 3.6f, 1.2f), V(0.3f, 4.4f, 1.8f) },
        };
        for (int i = 0; i < br.Length; i++)
            Path(m, br[i], new[] { 0.1f, 0.06f, 0.02f }, 3, InkBark, 112 + i, 0.08f);
        int s = 0;
        foreach (Vector3[] b in br)
            for (int j = 1; j < 3; j++)
            {
                Vector3 p = b[j] + V(0, 0.1f, 0);
                Tier(m, p, 0.42f + 0.12f * H(120, s), 0.25f, 0.18f, 3, s % 3 == 0 ? Peach : s % 3 == 1 ? PlumRed : PlumPink, 121 + s, 0.4f);
                if (j == 2)
                    Tier(m, (p + b[j - 1]) * 0.5f + V(0.1f, 0.15f, 0), 0.32f, 0.2f, 0.14f, 3, s % 2 == 0 ? PlumPink : Pearl, 141 + s, 0.4f);
                s++;
            }
        Tier(m, V(0.5f, 3.6f, 0), 0.45f, 0.25f, 0.18f, 3, PlumRed, 160, 0.4f);
    }

    /// <summary>Willow: a gnarled leaning bole, a small cap, and a curtain of long tapering strips hanging in the wind.</summary>
    private static void Willow(Mesh3D m, bool b)
    {
        float h = b ? 7.4f : 6.2f;
        Path(m, new[] { V(0, -0.3f, 0), V(0.6f, 2.0f, 0.2f), V(0.2f, h * 0.7f, 0), V(0.5f, h, 0.2f) }, new[] { 0.45f, 0.34f, 0.26f, 0.14f }, 5, Hex(0x5a4a3a), 171, 0.03f);
        Color leaf = b ? Hex(0x6f9a62) : WillowGreen;
        Tier(m, V(0.4f, h + 0.1f, 0.1f), 2.6f, 0.8f, 0.3f, 7, leaf.Darkened(0.05f), 172, 0.4f);
        Tier(m, V(0.6f, h + 0.9f, 0.2f), 1.5f, 0.6f, 0.25f, 6, WillowFresh, 173, 0.5f);
        int n = b ? 24 : 20;
        for (int i = 0; i < n; i++)
        {
            float a = Mathf.Tau * (i + 0.5f * H(174, i)) / n;
            bool inner = i % 3 == 2;
            float r = (inner ? 1.4f : 2.6f) * (0.8f + 0.35f * H(175, i));
            Vector3 o = Dir(a), s = Dir(a + Mathf.Pi / 2);
            Vector3 top = V(0.4f, h + 0.1f - (inner ? 0 : 0.3f * H(176, i)), 0.1f) + o * r;
            float len = (b ? 5.0f : 3.8f) * (0.65f + 0.5f * H(177, i));
            Vector3 tip = top + o * (0.4f + 0.5f * H(178, i)) + V(0, -len, 0);
            Color c = Vary(i % 2 == 0 ? leaf : WillowFresh, 179, i, 0.08f);
            Blade2(m, top - s * 0.28f, top + s * 0.28f, tip, c, 0.9f);
        }
    }

    /// <summary>Huangshan pine: a crooked trunk, horizontal arms, and flat cloud pads stepping out to the sides.</summary>
    private static void PineA(Mesh3D m)
    {
        Path(m, new[] { V(0, -0.3f, 0), V(0.7f, 2.4f, 0.1f), V(0.2f, 4.6f, 0.3f), V(1.3f, 6.6f, 0.1f), V(0.9f, 8.2f, 0.4f) },
            new[] { 0.45f, 0.36f, 0.28f, 0.2f, 0.1f }, 5, PineBark, 201, 0.03f);
        Limb(m, V(0.3f, 4.2f, 0.25f), V(-3.1f, 4.7f, 0.5f), 0.17f, 0.05f, 4, PineBark, 0.1f, 202);
        Limb(m, V(1.0f, 6.0f, 0.15f), V(3.8f, 6.3f, -0.5f), 0.15f, 0.05f, 4, PineBark, 0.1f, 203);
        Limb(m, V(1.2f, 7.3f, 0.2f), V(-1.6f, 7.9f, -0.5f), 0.12f, 0.04f, 4, PineBark, 0.1f, 204);
        Tier(m, V(-3.0f, 4.95f, 0.5f), 2.4f, 0.4f, 0.22f, 7, Needle, 205, 0.4f, squash: 0.7f);
        Tier(m, V(3.6f, 6.55f, -0.5f), 2.2f, 0.4f, 0.2f, 7, Needle.Lightened(0.03f), 206, 0.45f, squash: 0.7f);
        Tier(m, V(-1.5f, 8.1f, -0.5f), 1.9f, 0.35f, 0.2f, 7, NeedleLight.Darkened(0.04f), 207, 0.5f, squash: 0.75f);
        Tier(m, V(0.9f, 8.6f, 0.4f), 2.6f, 0.45f, 0.22f, 7, NeedleLight, 208, 0.5f, squash: 0.8f);
        Tier(m, V(1.6f, 9.3f, 0.2f), 1.3f, 0.3f, 0.15f, 6, NeedleLight.Lightened(0.05f), 209, 0.6f);
    }

    /// <summary>The second Huangshan form: taller, arms alternating left and right, pads in storeys like a pagoda.</summary>
    private static void PineB(Mesh3D m)
    {
        Path(m, new[] { V(0, -0.3f, 0), V(-0.5f, 3f, 0.2f), V(0.4f, 6f, 0), V(-0.2f, 9f, 0.3f), V(0.3f, 11f, 0) },
            new[] { 0.5f, 0.38f, 0.28f, 0.18f, 0.08f }, 5, PineBark, 211, 0.03f);
        Limb(m, V(-0.3f, 4.5f, 0.1f), V(3.4f, 4.9f, 0.3f), 0.17f, 0.05f, 4, PineBark, 0.1f, 212);
        Limb(m, V(0.3f, 6.5f, 0), V(-3.0f, 7.0f, -0.4f), 0.15f, 0.05f, 4, PineBark, 0.1f, 213);
        Limb(m, V(0, 8.6f, 0.2f), V(2.4f, 9.0f, 0.6f), 0.12f, 0.04f, 4, PineBark, 0.1f, 214);
        Tier(m, V(3.3f, 5.15f, 0.3f), 2.5f, 0.4f, 0.22f, 7, Needle, 215, 0.4f, squash: 0.7f);
        Tier(m, V(-2.9f, 7.25f, -0.4f), 2.3f, 0.4f, 0.2f, 7, Needle.Lightened(0.03f), 216, 0.45f, squash: 0.7f);
        Tier(m, V(2.3f, 9.25f, 0.6f), 1.9f, 0.35f, 0.2f, 7, NeedleLight.Darkened(0.03f), 217, 0.5f, squash: 0.75f);
        Tier(m, V(0.3f, 11.2f, 0), 2.0f, 0.4f, 0.2f, 7, NeedleLight, 218, 0.55f);
        Tier(m, V(0.1f, 11.8f, 0.1f), 1.0f, 0.3f, 0.15f, 5, NeedleLight.Lightened(0.05f), 219, 0.6f);
    }

    /// <summary>The cliff pine: small and dark, cantilevered sideways off its rock with one long welcoming arm.</summary>
    private static void RidgePine(Mesh3D m)
    {
        Path(m, new[] { V(0, -0.3f, 0), V(0.5f, 1.2f, 0), V(1.8f, 2.0f, 0.2f), V(3.2f, 2.4f, 0) }, new[] { 0.3f, 0.22f, 0.14f, 0.06f }, 4, InkBark, 221, 0.04f);
        Limb(m, V(0.6f, 1.4f, 0), V(0.2f, 3.0f, 0.3f), 0.12f, 0.05f, 4, InkBark, 0.1f, 222);
        Tier(m, V(3.1f, 2.75f, 0), 1.7f, 0.35f, 0.18f, 6, NeedleInk, 223, 0.45f, squash: 0.7f);
        Tier(m, V(1.7f, 2.45f, 0.3f), 1.3f, 0.3f, 0.16f, 6, NeedleInk.Lightened(0.05f), 224, 0.4f, squash: 0.8f);
        Tier(m, V(0.2f, 3.3f, 0.3f), 1.4f, 0.35f, 0.18f, 6, Needle.Darkened(0.08f), 225, 0.45f);
    }

    /// <summary>Umbrella pine: a tall bare bole and one wide flat parasol with two side pads.</summary>
    private static void UmbrellaPine(Mesh3D m)
    {
        Path(m, new[] { V(0, -0.3f, 0), V(0.4f, 4f, 0), V(0.2f, 8f, 0.2f), V(0.6f, 10.6f, 0.1f) }, new[] { 0.42f, 0.32f, 0.24f, 0.18f }, 5, PineBark, 231, 0.03f);
        Vector3 f = V(0.6f, 10.4f, 0.1f);
        Limb(m, f, V(3.0f, 11.2f, 0.4f), 0.13f, 0.05f, 3, PineBark, 0.1f, 232);
        Limb(m, f, V(-2.0f, 11.0f, -1.0f), 0.13f, 0.05f, 3, PineBark, 0.1f, 233);
        Limb(m, f, V(0.4f, 11.1f, -2.6f), 0.12f, 0.05f, 3, PineBark, 0.1f, 234);
        Limb(m, f, V(-0.6f, 11.2f, 2.2f), 0.12f, 0.05f, 3, PineBark, 0.1f, 235);
        Tier(m, V(0.4f, 11.6f, 0.1f), 4.6f, 0.9f, 0.45f, 9, Needle, 236, 0.4f);
        Tier(m, V(2.6f, 11.1f, 0.6f), 2.2f, 0.5f, 0.3f, 6, NeedleLight.Darkened(0.04f), 237, 0.45f);
        Tier(m, V(-1.8f, 11.0f, -1.0f), 2.0f, 0.5f, 0.3f, 6, NeedleLight.Darkened(0.02f), 238, 0.45f);
        Tier(m, V(0.2f, 12.4f, 0), 2.2f, 0.5f, 0.2f, 6, NeedleLight.Lightened(0.04f), 239, 0.55f);
    }

    /// <summary>Columnar cypress: one faceted flame-shaped spindle, its rings twisted for crisp diamond facets.</summary>
    private static void Cypress(Mesh3D m)
    {
        Limb(m, V(0, -0.3f, 0), V(0, 0.8f, 0), 0.3f, 0.25f, 4, BarkDark, 0, 241);
        Spindle(m, V(0, 0.5f, 0), new[] { 0f, 1.8f, 5f, 8f, 10.5f, 12.6f }, new[] { 0.6f, 1.35f, 1.4f, 1.0f, 0.5f, 0f }, 6, V(0.5f, 0, 0.2f), CypressGreen, 242, 0.25f);
    }

    /// <summary>Twin cypress: two slender spindles from one root, one shorter.</summary>
    private static void CypressB(Mesh3D m)
    {
        Limb(m, V(0.3f, -0.3f, 0), V(0.3f, 0.8f, 0), 0.26f, 0.22f, 4, BarkDark, 0, 251);
        Limb(m, V(-0.8f, -0.3f, 0.5f), V(-0.85f, 0.6f, 0.5f), 0.22f, 0.18f, 4, BarkDark, 0, 252);
        Spindle(m, V(0.3f, 0.4f, 0), new[] { 0f, 1.6f, 4.5f, 7.5f, 10f, 12.5f, 14f }, new[] { 0.5f, 1.05f, 1.1f, 0.9f, 0.6f, 0.3f, 0f }, 5, V(0.3f, 0, -0.3f), CypressGreen.Darkened(0.05f), 253, 0.25f);
        Spindle(m, V(-0.85f, 0.3f, 0.5f), new[] { 0f, 1.4f, 4f, 6.5f, 8.6f }, new[] { 0.4f, 0.85f, 0.8f, 0.45f, 0f }, 5, V(-0.5f, 0, 0.3f), CypressGreen.Lightened(0.05f), 254, 0.3f);
    }

    /// <summary>Spruce in drooping, jagged skirts; snow forms carry white over each tier, edged in a zigzag.</summary>
    private static void Spruce(Mesh3D m, bool snow, bool slim)
    {
        Color green = snow ? SnowNeedle : SpruceGreen;
        Color? white = snow ? Snow : null;
        Limb(m, V(0, -0.3f, 0), V(0, 2.0f, 0), 0.32f, 0.22f, 5, BarkDark, 0, 261);
        if (!snow)
        {
            Skirt(m, V(0, 1.6f, 0), 2.8f, 3.6f, 8, green, 262, 0.3f, null);
            Skirt(m, V(0, 3.7f, 0), 2.2f, 3.2f, 8, green.Lightened(0.03f), 263, 0.4f, null);
            Skirt(m, V(0, 5.5f, 0), 1.5f, 3.0f, 8, green.Lightened(0.06f), 264, 0.5f, null);
        }
        else if (!slim)
        {
            Skirt(m, V(0, 1.5f, 0), 3.0f, 3.2f, 8, green, 265, 0.3f, white);
            Skirt(m, V(0, 3.4f, 0), 2.3f, 3.0f, 8, green, 266, 0.35f, white);
            Skirt(m, V(0, 5.2f, 0), 1.6f, 2.8f, 8, green, 267, 0.45f, white);
            Skirt(m, V(0, 6.9f, 0), 0.9f, 2.3f, 6, green, 268, 0.55f, white);
        }
        else
        {
            Skirt(m, V(0, 1.5f, 0), 2.2f, 2.8f, 6, green, 269, 0.3f, white);
            Skirt(m, V(0, 3.2f, 0), 1.9f, 2.6f, 6, green, 270, 0.35f, white);
            Skirt(m, V(0, 4.8f, 0), 1.5f, 2.5f, 6, green, 271, 0.4f, white);
            Skirt(m, V(0, 6.3f, 0), 1.1f, 2.3f, 6, green, 272, 0.5f, white);
            Skirt(m, V(0, 7.7f, 0), 0.6f, 2.0f, 6, green, 273, 0.6f, white);
        }
    }

    /// <summary>A bare twisted tree, its limbs forking and thinning to points.</summary>
    private static void DeadTree(Mesh3D m)
    {
        Path(m, new[] { V(0, -0.3f, 0), V(0.4f, 2.2f, 0.2f), V(-0.2f, 4.4f, 0.1f), V(0.3f, 6.2f, -0.2f) }, new[] { 0.4f, 0.3f, 0.2f, 0.06f }, 5, DeadBark, 281, 0.02f);
        Vector3[][] br =
        {
            new[] { V(0.4f, 2.6f, 0.2f), V(2.0f, 3.6f, 0.6f), V(2.6f, 5.0f, 1.4f) },
            new[] { V(-0.1f, 3.8f, 0.1f), V(-1.8f, 4.8f, -0.4f), V(-2.2f, 6.3f, -1.0f) },
            new[] { V(0.1f, 5.0f, 0), V(1.4f, 6.3f, -0.8f), V(1.1f, 7.4f, -1.6f) },
            new[] { V(0, 4.6f, 0.1f), V(-0.6f, 5.8f, 1.2f), V(-1.6f, 6.4f, 2.0f) },
            new[] { V(0.3f, 1.6f, 0.2f), V(1.6f, 2.0f, -0.9f), V(2.2f, 2.9f, -1.6f) },
        };
        for (int i = 0; i < br.Length; i++)
            Path(m, br[i], new[] { 0.14f, 0.07f, 0f }, 3, Vary(DeadBark, 282, i, 0.08f), 283 + i, 0.06f);
    }

    /// <summary>A snapped, leaning snag with a jagged break, two dead arms and roots gripping the ground.</summary>
    private static void DeadTreeB(Mesh3D m)
    {
        Path(m, new[] { V(0, -0.3f, 0), V(0.8f, 2.0f, 0), V(1.9f, 3.8f, 0.3f) }, new[] { 0.5f, 0.36f, 0.28f }, 5, DeadDark, 291, 0.02f);
        Vector3 top = V(1.9f, 3.8f, 0.3f);
        for (int i = 0; i < 3; i++)
        {
            Vector3 o = Dir(i * 2.1f) * 0.18f;
            Limb(m, top + o, top + o * 1.3f + V(0.15f, 0.5f + 0.5f * H(292, i), 0), 0.12f, 0, 3, DeadDark.Lightened(0.05f), 0, 293 + i);
        }
        Path(m, new[] { V(1.0f, 2.3f, 0), V(0.2f, 3.4f, 0.8f), V(-0.4f, 4.6f, 1.0f) }, new[] { 0.14f, 0.07f, 0f }, 3, DeadDark, 296, 0.06f);
        Path(m, new[] { V(1.5f, 3.1f, 0.2f), V(2.8f, 3.5f, -0.6f), V(3.3f, 4.4f, -1.2f) }, new[] { 0.12f, 0.06f, 0f }, 3, DeadDark, 297, 0.06f);
        for (int i = 0; i < 3; i++)
        {
            Vector3 o = Dir(i * 2.2f + 0.5f);
            Limb(m, o * 0.3f + V(0, 0.4f, 0), o * 1.3f + V(0, -0.15f, 0), 0.18f, 0.04f, 3, DeadDark, 0, 298 + i);
        }
    }

    /// <summary>Spirit tree: a pale spiral bole under jade tiers that float apart, glowing tassels and motes.</summary>
    private static void SpiritTree(Mesh3D m)
    {
        Path(m, new[] { V(0, -0.3f, 0), V(0.5f, 2.0f, 0.3f), V(-0.3f, 3.8f, 0.1f), V(0.3f, 5.4f, -0.3f), V(0, 6.8f, 0) },
            new[] { 0.42f, 0.3f, 0.24f, 0.16f, 0.08f }, 5, SpiritBark, 311, 0.03f, 0.15f);
        Tier(m, V(0, 5.3f, 0), 2.6f, 0.6f, 0.35f, 7, Hex(0x5fd0b0), 312, 0.5f, glow: 0.8f);
        Tier(m, V(0.2f, 6.9f, 0.1f), 2.0f, 0.55f, 0.3f, 7, Hex(0x7fe0c4), 313, 0.55f, glow: 0.85f);
        Tier(m, V(-0.1f, 8.2f, 0), 1.4f, 0.5f, 0.25f, 6, Hex(0x9ff0d8), 314, 0.6f, glow: 0.9f);
        Tier(m, V(0, 9.2f, 0), 0.7f, 0.45f, 0.2f, 5, Hex(0xd0fff0), 315, 0.7f, glow: 1f);
        for (int i = 0; i < 6; i++)
        {
            float a = i * Mathf.Tau / 6 + 0.3f;
            Vector3 o = Dir(a), s = Dir(a + Mathf.Pi / 2), top = V(0, 5.1f, 0) + o * 2.2f;
            Blade2(m, top - s * 0.12f, top + s * 0.12f, top + o * 0.2f + V(0, -1.2f - 0.6f * H(316, i), 0), Hex(0xbff0e0), 0.9f, 1f);
        }
        Orb(m, V(1.6f, 3.4f, 0.8f), 0.16f, 0.2f, Jade, 1f);
        Orb(m, V(-1.3f, 7.6f, -0.9f), 0.13f, 0.16f, Jade, 1f);
    }

    /// <summary>The second spirit tree: azure and violet, a wide flat parasol with glowing strands falling from its rim.</summary>
    private static void SpiritTreeB(Mesh3D m)
    {
        Path(m, new[] { V(0, -0.3f, 0), V(-0.4f, 2.5f, 0.2f), V(0.3f, 5.0f, 0), V(0, 6.5f, 0.2f) }, new[] { 0.38f, 0.28f, 0.2f, 0.12f }, 5, Hex(0xc8d0e0), 321, 0.03f, 0.15f);
        Tier(m, V(0, 6.8f, 0.1f), 3.6f, 0.7f, 0.3f, 8, Hex(0x8fb8e8), 322, 0.45f, glow: 0.7f);
        Tier(m, V(0.2f, 7.6f, 0), 2.2f, 0.55f, 0.25f, 7, Hex(0xb8a8f0), 323, 0.55f, glow: 0.8f);
        Tier(m, V(0, 8.3f, 0), 1.1f, 0.4f, 0.2f, 5, Hex(0xe0d8ff), 324, 0.65f, glow: 1f);
        for (int i = 0; i < 14; i++)
        {
            float a = Mathf.Tau * (i + 0.4f * H(325, i)) / 14;
            Vector3 o = Dir(a), s = Dir(a + Mathf.Pi / 2), top = V(0, 6.6f, 0.1f) + o * (2.6f + 0.6f * H(326, i));
            Blade2(m, top - s * 0.1f, top + s * 0.1f, top + V(0, -2.0f - 1.2f * H(327, i), 0), Hex(0xa8c8f0), 0.9f, 0.9f);
        }
    }

    /// <summary>Tamarisk: a fan of thin stems tipped with feathery grey-green plumes that blush pink at the ends.</summary>
    private static void Tamarisk(Mesh3D m)
    {
        for (int i = 0; i < 5; i++)
        {
            float a = Mathf.Tau * (i + 0.4f * H(341, i)) / 5;
            Vector3 b = Dir(a) * 0.2f + V(0, -0.2f, 0);
            Vector3 t = Dir(a) * (1.0f + 0.6f * H(342, i)) + V(0, 2.0f + 0.8f * H(343, i), 0);
            Limb(m, b, t, 0.09f, 0.05f, 3, Hex(0x7a5a48), 0.05f, 344 + i);
            Vector3 d = (t - b + V(0, 1.5f, 0)).Normalized();
            Vector3 mid = t + d * 1.0f, tip = t + d * 2.6f;
            Limb(m, t, mid, 0.08f, 0.55f, 5, Vary(Hex(0x8a9a7e), 349, i, 0.06f), 0.5f, 350 + i);
            Limb(m, mid, tip, 0.55f, 0f, 5, Vary(Hex(0xd8a0b0), 355, i, 0.06f), 0.7f, 360 + i);
        }
    }

    /// <summary>Saxaul: three gnarled grey limbs sprawling low, a few sparse olive tufts.</summary>
    private static void Saxaul(Mesh3D m)
    {
        Color bark = Hex(0x7e6e5a), tuft = Hex(0x8a8a52);
        for (int i = 0; i < 3; i++)
        {
            float a = i * 2.1f + 0.3f;
            Vector3 o = Dir(a), s = Dir(a + 1.2f);
            Vector3 p1 = o * 0.6f + V(0, 0.9f, 0), p2 = o * 1.4f + s * 0.5f + V(0, 1.6f, 0), p3 = o * 2.2f - s * 0.2f + V(0, 2.0f + 0.5f * H(371, i), 0);
            Path(m, new[] { V(0, -0.2f, 0), p1, p2, p3 }, new[] { 0.2f, 0.15f, 0.1f, 0.04f }, 4, Vary(bark, 372, i), 373 + i, 0.04f);
            Tier(m, p3 + V(0, 0.15f, 0), 0.75f, 0.3f, 0.15f, 5, Vary(tuft, 376, i), 377 + i, 0.5f);
            if (i < 2)
                Tier(m, p2 + V(0, 0.2f, 0), 0.6f, 0.25f, 0.15f, 5, tuft.Darkened(0.06f), 380 + i, 0.45f);
        }
    }

    /// <summary>Marsh cypress: a flared buttress foot, knees in the mud, sparse drooping olive tiers trailing grey moss.</summary>
    private static void MarshTree(Mesh3D m)
    {
        Color bark = Hex(0x5a4a3a);
        Limb(m, V(0, -0.3f, 0), V(0, 1.6f, 0), 1.2f, 0.36f, 6, bark, 0, 391);
        Path(m, new[] { V(0, 1.6f, 0), V(0.3f, 4.5f, 0.1f), V(0.1f, 7.6f, 0.2f) }, new[] { 0.36f, 0.27f, 0.15f }, 5, bark, 392, 0.03f);
        for (int i = 0; i < 3; i++)
        {
            Vector3 p = Dir(i * 2.3f + 0.6f) * (1.7f + 0.4f * H(393, i));
            Limb(m, p + V(0, -0.1f, 0), p + V(0, 0.6f + 0.3f * H(394, i), 0), 0.15f, 0, 4, bark.Lightened(0.05f), 0, 395 + i);
        }
        Tier(m, V(0.2f, 6.2f, 0.1f), 2.4f, 0.35f, 0.5f, 7, MarshGreen, 398, 0.4f);
        Tier(m, V(-0.6f, 7.4f, 0.4f), 1.8f, 0.3f, 0.4f, 6, MarshGreen.Lightened(0.05f), 399, 0.5f);
        Tier(m, V(0.4f, 8.4f, -0.2f), 1.3f, 0.3f, 0.3f, 6, MarshGreen.Lightened(0.09f), 400, 0.6f);
        for (int i = 0; i < 8; i++)
        {
            float a = i * Mathf.Tau / 8 + 0.2f;
            Vector3 o = Dir(a), s = Dir(a + Mathf.Pi / 2), top = V(0.2f, 5.8f, 0.1f) + o * 1.9f;
            Blade2(m, top - s * 0.15f, top + s * 0.15f, top + V(0, -1.4f - 0.8f * H(401, i), 0), Moss, 0.8f);
        }
    }

    /// <summary>Mangrove: the bole stands on arching stilt roots; a low, dark, flat crown.</summary>
    private static void Mangrove(Mesh3D m)
    {
        Color bark = Hex(0x6a5848), leaf = Hex(0x35674a);
        Path(m, new[] { V(0, 1.6f, 0), V(0.2f, 3.6f, 0.1f), V(0, 5.0f, 0.2f) }, new[] { 0.3f, 0.24f, 0.14f }, 5, bark, 411, 0.03f);
        for (int i = 0; i < 5; i++)
        {
            Vector3 o = Dir(i * Mathf.Tau / 5 + 0.3f);
            Limb(m, o * 0.15f + V(0, 2.3f, 0), o * (2.0f + 0.4f * H(412, i)) + V(0, -0.2f, 0), 0.13f, 0.09f, 3, bark, 0, 413 + i);
        }
        Tier(m, V(0, 5.2f, 0), 3.2f, 0.7f, 0.4f, 8, leaf, 418, 0.4f);
        Tier(m, V(1.2f, 5.8f, 0.6f), 1.8f, 0.5f, 0.3f, 6, leaf.Lightened(0.06f), 419, 0.5f);
        Tier(m, V(-1.1f, 5.9f, -0.5f), 1.7f, 0.5f, 0.3f, 6, leaf.Lightened(0.03f), 420, 0.5f);
    }

    /// <summary>
    /// A bamboo clump: culms leaning out from one root, arching as they rise, jointed (a flare and a tone change at
    /// every node), each topped by fans of sharp drooping leaf blades.
    /// </summary>
    private static void Bamboo(Mesh3D m, int culms, int blades, float hMin, float hMax, Color culm, Color leaf, int seed)
    {
        for (int c = 0; c < culms; c++)
        {
            float a = Mathf.Tau * (c + 0.7f * H(seed, c)) / culms;
            Vector3 o = Dir(a);
            float d = 0.15f + 0.55f * H(seed, c + 10), h = hMin + (hMax - hMin) * H(seed, c + 20);
            float lean = 0.06f + 0.14f * H(seed, c + 30), r = 0.11f * (0.8f + 0.4f * H(seed, c + 40));
            Vector3 p = o * d + V(0, -0.2f, 0);
            var nodes = new Vector3[4];
            nodes[0] = p;
            for (int k = 1; k < 4; k++)
            {
                Vector3 step = (o * lean * (1f + 0.8f * k) + Vector3.Up).Normalized() * (h / 3f);
                nodes[k] = nodes[k - 1] + step;
                float rb = r * (1f - 0.25f * (k - 1));
                Limb(m, nodes[k - 1], nodes[k], rb, rb * 1.05f, 3, k % 2 == 0 ? culm.Darkened(0.1f) : Vary(culm, seed, c * 4 + k, 0.06f), 0.15f + 0.15f * k, seed + c * 4 + k);
            }
            // Leaf fans at the top two nodes, swung to different sides.
            for (int f = 0; f < 2; f++)
            {
                Vector3 q = nodes[3 - f];
                float fa = a + (H(seed, c + 50 + f) - 0.5f) * 1.2f + f * 2.4f;
                for (int b = 0; b < blades; b++)
                {
                    float ang = fa + (b - (blades - 1) / 2f) * 0.5f;
                    float len = 1.2f + 0.5f * H(seed, c * 8 + b + 60), droop = 0.25f + 0.35f * H(seed, c * 8 + b + 90);
                    Vector3 dir = Dir(ang) * MathF.Cos(droop) + V(0, -MathF.Sin(droop), 0), s = Dir(ang + Mathf.Pi / 2);
                    Vector3 root = q + dir * 0.1f;
                    m.TriFacing(root - s * 0.12f, root + s * 0.12f, root + dir * len, Vector3.Up, Vary(b % 2 == 0 ? leaf : leaf.Lightened(0.08f), seed, c * 8 + b + 120, 0.06f), 0.9f);
                }
            }
        }
        // Young shoots at the foot.
        Limb(m, V(0.5f, -0.1f, -0.4f), V(0.55f, 1.3f, -0.45f), 0.12f, 0, 3, Ochre, 0.1f, seed + 200);
        Limb(m, V(-0.6f, -0.1f, 0.3f), V(-0.65f, 0.9f, 0.35f), 0.1f, 0, 3, Ochre.Darkened(0.1f), 0.1f, seed + 201);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Shrubs, stones and oddities.

    private static void Bush(Mesh3D m)
    {
        Tier(m, V(0, 0.55f, 0), 1.3f, 0.5f, 0.45f, 7, LeafMid, 501, 0.25f);
        Tier(m, V(0.2f, 1.1f, 0.1f), 0.85f, 0.45f, 0.3f, 6, LeafFresh.Darkened(0.05f), 502, 0.3f);
        Tier(m, V(0.9f, 0.45f, 0.5f), 0.7f, 0.35f, 0.3f, 5, LeafDeep, 503, 0.25f);
    }

    /// <summary>A dark clipped box shrub: three tight star-cut lumps.</summary>
    private static void BushB(Mesh3D m)
    {
        Tier(m, V(0, 0.5f, 0), 1.0f, 0.55f, 0.45f, 5, Hex(0x3a6a4a), 511, 0.2f, star: 0.2f);
        Tier(m, V(0.8f, 0.4f, -0.3f), 0.75f, 0.45f, 0.35f, 4, Hex(0x35604a), 512, 0.2f, star: 0.2f);
        Tier(m, V(-0.5f, 0.45f, 0.6f), 0.7f, 0.45f, 0.35f, 4, Hex(0x40704e), 513, 0.2f, star: 0.2f);
    }

    /// <summary>Azalea: a green mound wearing a magenta crown and a few loose bloom tufts.</summary>
    private static void Azalea(Mesh3D m)
    {
        Tier(m, V(0, 0.5f, 0), 1.2f, 0.45f, 0.45f, 7, LeafDeep, 521, 0.25f);
        Tier(m, V(0.1f, 0.95f, 0), 0.9f, 0.4f, 0.2f, 6, Hex(0xd84a6a), 522, 0.3f);
        for (int i = 0; i < 4; i++)
        {
            Vector3 p = Dir(i * 1.6f + 0.4f) * 1.0f + V(0, 0.75f, 0);
            Tier(m, p, 0.3f, 0.18f, 0.12f, 3, i % 2 == 0 ? Hex(0xe86a8a) : Hex(0xc8385a), 523 + i, 0.3f);
        }
    }

    /// <summary>A charred stump: jagged broken crown with a smouldering heart, burnt roots and a fallen log.</summary>
    private static void Stump(Mesh3D m)
    {
        const int n = 6;
        var lo = new Vector3[n];
        var hi = new Vector3[n];
        for (int i = 0; i < n; i++)
        {
            Vector3 o = Dir(Mathf.Tau * i / n);
            lo[i] = o * 0.62f + V(0, -0.2f, 0);
            hi[i] = o * 0.5f + V(0, i % 2 == 0 ? 1.25f : 0.75f + 0.2f * H(531, i), 0);
        }
        Vector3 heart = V(0, 0.8f, 0);
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            Vector3 mid = (lo[i] + lo[j] + hi[i] + hi[j]) / 4f;
            m.QuadFacing(lo[i], lo[j], hi[j], hi[i], mid - V(0, mid.Y, 0), Vary(Charcoal, 532, i, 0.1f));
            bool ember = i == 2;
            m.TriFacing(heart, hi[i], hi[j], Vector3.Up, ember ? Ember.Darkened(0.2f) : Hex(0x3a2a22), 0, ember ? 0.7f : 0f);
        }
        for (int i = 0; i < 3; i++)
        {
            Vector3 o = Dir(i * 2.1f + 0.4f);
            Limb(m, o * 0.4f + V(0, 0.3f, 0), o * 1.2f + V(0, -0.1f, 0), 0.2f, 0.05f, 3, Charcoal, 0, 533 + i);
        }
        Limb(m, V(0.9f, 0.25f, 0.6f), V(2.6f, 0.3f, -0.4f), 0.26f, 0.2f, 5, Hex(0x3a302a), 0, 536);
    }

    /// <summary>A Taihu scholar's stone: two contorted limestone arms joined above a hole, on a low root stone.</summary>
    private static void ScholarRock(Mesh3D m)
    {
        Stone(m, V(0, 0, 0), 1.0f, 0.5f, 5, Taihu.Darkened(0.1f), 551, moss: Malachite);
        Path(m, new[] { V(-0.5f, 0, 0), V(-0.9f, 1.4f, 0.2f), V(-0.4f, 2.8f, -0.1f), V(-0.2f, 3.8f, 0.1f) }, new[] { 0.7f, 0.4f, 0.55f, 0.45f }, 5, Taihu, 552);
        Path(m, new[] { V(0.6f, 0, 0.1f), V(0.9f, 1.2f, -0.2f), V(0.5f, 2.5f, 0.1f), V(-0.3f, 3.3f, 0) }, new[] { 0.6f, 0.5f, 0.35f, 0.4f }, 5, Taihu.Lightened(0.04f), 553);
        Path(m, new[] { V(-0.2f, 3.8f, 0.1f), V(0.4f, 4.6f, 0), V(0.1f, 5.1f, -0.2f) }, new[] { 0.45f, 0.3f, 0f }, 5, Taihu.Lightened(0.08f), 554);
    }

    /// <summary>Demon spikes: three horns curving out of the ground, black, their tips smouldering.</summary>
    private static void Spike(Mesh3D m)
    {
        float[] hs = { 5.5f, 3.6f, 2.6f };
        for (int i = 0; i < 3; i++)
        {
            float a = i * 2.2f + 0.5f, h = hs[i];
            Vector3 o = Dir(a), b = i == 0 ? Vector3.Zero : o * (0.9f + 0.3f * i);
            Vector3 p0 = b + V(0, -0.3f, 0), p1 = b + o * h * 0.12f + V(0, h * 0.5f, 0), p2 = b + o * h * 0.42f + V(0, h, 0);
            Limb(m, p0, p1, h * 0.16f, h * 0.09f, 5, Hex(0x2a1e22), 0, 561 + i);
            Limb(m, p1, p2, h * 0.09f, 0, 5, Hex(0x5a1a1a), 0, 564 + i, glow: 0.5f);
        }
    }

    /// <summary>Obsidian blades: flat dark shards splitting out of a red rock.</summary>
    private static void SpikeB(Mesh3D m)
    {
        Stone(m, V(0, 0, 0), 1.1f, 0.6f, 5, Hex(0x4a2020), 571, glowFrac: 0.2f);
        for (int i = 0; i < 5; i++)
        {
            float a = i * 1.3f + 0.2f, h = 2.5f + 2.5f * H(572, i);
            Vector3 o = Dir(a), s = Dir(a + Mathf.Pi / 2), b = o * (0.2f + 0.3f * H(573, i));
            Vector3 tip = b + o * h * 0.3f + V(0, h, 0);
            Vector3 c0 = b - s * 0.35f, c1 = b + o * 0.1f, c2 = b + s * 0.35f, c3 = b - o * 0.1f;
            Color col = Vary(Hex(0x221a20), 574, i, 0.1f);
            m.TriFacing(c0, c1, tip, o + s * -0.2f, col);
            m.TriFacing(c1, c2, tip, o + s * 0.2f, col.Lightened(0.08f));
            m.TriFacing(c2, c3, tip, -o + s * 0.2f, col.Darkened(0.05f));
            m.TriFacing(c3, c0, tip, -o - s * 0.2f, i % 2 == 0 ? Hex(0x8a2a1a) : col, 0, i % 2 == 0 ? 0.6f : 0f);
        }
    }

    /// <summary>Bones: a spine with curved ribs and a skull with dark sockets.</summary>
    private static void Bones(Mesh3D m)
    {
        Limb(m, V(-1.2f, 0.15f, 0), V(1.1f, 0.25f, 0.2f), 0.08f, 0.06f, 3, BoneWhite, 0, 581);
        for (int i = 0; i < 4; i++)
        {
            float x = -0.6f + i * 0.45f;
            float side = i % 2 == 0 ? 1 : -1;
            Path(m, new[] { V(x, 0.2f, 0.1f), V(x + 0.1f, 0.6f, 0.1f + side * 0.4f), V(x + 0.15f, 0.05f, 0.1f + side * 0.75f) }, new[] { 0.05f, 0.04f, 0f }, 3, BoneWhite.Darkened(0.05f * i), 582 + i);
        }
        Tier(m, V(1.5f, 0.22f, 0.3f), 0.32f, 0.25f, 0.15f, 5, BoneWhite.Lightened(0.05f), 590, 0);
        m.TriFacing(V(1.78f, 0.28f, 0.22f), V(1.78f, 0.28f, 0.34f), V(1.76f, 0.2f, 0.28f), Vector3.Right, Hex(0x1c1712));
        m.TriFacing(V(1.78f, 0.28f, 0.4f), V(1.78f, 0.28f, 0.5f), V(1.76f, 0.2f, 0.45f), Vector3.Right, Hex(0x1c1712));
    }

    // ---------------------------------------------------------------------------------------------------------
    // Landforms.

    /// <summary>
    /// A Guilin tower karst, 40 m tall at scale 1: an undercut foot, a bulging leaning body with vertical brush-stroke
    /// streaks and green ledge bands, a rounded green crown, a pine tuft on top and two pines clinging to its sides.
    /// </summary>
    private static void Pillar(Mesh3D m)
    {
        float[] ts = { 0f, 0.1f, 0.25f, 0.42f, 0.6f, 0.76f, 0.88f, 0.96f };
        float[] rf = { 0.9f, 1.06f, 1.12f, 1.08f, 1.0f, 0.88f, 0.68f, 0.38f };
        bool[] green = { false, false, true, false, true, false, true, true };
        Vector3 top = Karst(m, 40f, 8f, ts, rf, green, 9, 5f, 701, out Vector3[] side);
        // The tuft: a small Huangshan pine and a shrub on the crown.
        Tier(m, top + V(-1.2f, -0.6f, 0.8f), 3.2f, 0.8f, 0.6f, 7, LeafDeep, 702, 0.25f);
        Limb(m, top + V(0.5f, -0.8f, 0), top + V(1.8f, 3.5f, 0.4f), 0.35f, 0.15f, 3, PineBark, 0.05f, 703);
        Tier(m, top + V(1.9f, 3.8f, 0.4f), 2.6f, 0.5f, 0.3f, 6, Needle, 704, 0.35f, squash: 0.8f);
        Tier(m, top + V(-0.2f, 2.6f, -0.6f), 1.9f, 0.45f, 0.25f, 6, NeedleLight, 705, 0.35f);
        Tier(m, top + V(3.4f, 2.4f, -0.4f), 1.6f, 0.4f, 0.25f, 6, Needle.Lightened(0.04f), 706, 0.35f);
        // Two pines clinging to the ledges.
        for (int i = 0; i < 2; i++)
        {
            Vector3 p = side[i];
            Vector3 o = new Vector3(p.X, 0, p.Z).Normalized();
            Limb(m, p - o * 0.5f, p + o * 1.6f + V(0, 1.2f, 0), 0.25f, 0.1f, 3, PineBark, 0.05f, 707 + i);
            Tier(m, p + o * 1.9f + V(0, 1.5f, 0), 2.0f, 0.4f, 0.25f, 6, NeedleInk.Lightened(0.06f), 709 + i, 0.35f);
        }
    }

    /// <summary>A low karst hill (a mogote), 16 m at scale 1: a broad green dome with grey cliff faces.</summary>
    private static void KarstHill(Mesh3D m)
    {
        float[] ts = { 0f, 0.25f, 0.55f, 0.8f, 0.94f };
        float[] rf = { 1.0f, 0.97f, 0.8f, 0.56f, 0.28f };
        bool[] green = { false, true, true, true, true };
        Vector3 top = Karst(m, 16f, 13f, ts, rf, green, 10, 1.5f, 721, out _);
        Tier(m, top + V(-1.5f, -0.4f, 1.0f), 3.5f, 1.0f, 0.6f, 7, LeafDeep, 722, 0.25f);
        Tier(m, top + V(2.5f, -1.6f, -2.0f), 2.6f, 0.9f, 0.5f, 6, LeafMid, 723, 0.25f);
        Tier(m, top + V(-3.0f, -2.6f, -2.4f), 2.2f, 0.8f, 0.5f, 6, Needle, 724, 0.25f);
    }

    /// <summary>
    /// The karst body: rings at heights <paramref name="ts"/> (0..1 of <paramref name="height"/>) and radii
    /// <paramref name="rf"/> (times <paramref name="r"/>), leaning by <paramref name="leanM"/> at the top. Columns of
    /// faces are streaked like texture strokes; rows marked green carry vegetation on their upper facets.
    /// Returns the crown point; <paramref name="ledges"/> gets two points on green ledges for clinging trees.
    /// </summary>
    private static Vector3 Karst(Mesh3D m, float height, float r, float[] ts, float[] rf, bool[] green, int n, float leanM, int seed, out Vector3[] ledges)
    {
        int L = ts.Length;
        Vector3 leanDir = Dir(H(seed, 1) * Mathf.Tau);
        var ring = new Vector3[L, n];
        var ctr = new Vector3[L];
        for (int l = 0; l < L; l++)
        {
            float t = ts[l];
            float y = l == 0 ? -0.04f * height : t * height;
            ctr[l] = leanDir * leanM * MathF.Pow(t, 1.6f) + V(0, y, 0);
            float rot = l * 0.37f + H(seed, l + 10) * 0.3f;
            for (int i = 0; i < n; i++)
            {
                float a = rot + Mathf.Tau * i / n;
                float rr = r * rf[l] * (0.86f + 0.28f * H(seed, l * 31 + i + 100));
                float dy = l > 0 && l < L - 1 ? (H(seed, l * 17 + i + 400) - 0.5f) * height * 0.03f : 0f;
                ring[l, i] = ctr[l] + Dir(a) * rr + V(0, dy, 0);
            }
        }
        Vector3 top = leanDir * leanM + V(0, height, 0);
        Color greenA = Malachite.Darkened(0.1f), greenB = LeafDeep;
        for (int l = 0; l < L - 1; l++)
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                Vector3 a = ring[l, i], b = ring[l, j], c = ring[l + 1, j], d = ring[l + 1, i];
                Vector3 axis = (ctr[l] + ctr[l + 1]) / 2f;
                bool streak = H(seed, 500 + i) < 0.35f;
                Color rock = Vary(streak ? LimeDark : Limestone, seed, l * 13 + i + 600, 0.06f);
                if (l == 0)
                    rock = rock.Lerp(Hex(0x5a6a5e), 0.45f);
                bool g = green[l];
                Color lowTri = g && H(seed, l * 7 + i + 700) > 0.7f ? greenB : rock;
                Color upTri = g && H(seed, l * 7 + i + 800) > 0.3f ? Vary(greenA, seed, l * 5 + i, 0.08f) : rock.Darkened(0.04f);
                m.TriFacing(a, b, c, (a + b + c) / 3f - axis, lowTri);
                m.TriFacing(a, c, d, (a + c + d) / 3f - axis, upTri);
            }
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            Vector3 a = ring[L - 1, i], b = ring[L - 1, j];
            m.TriFacing(top, a, b, (top + a + b) / 3f - ctr[L - 1] + V(0, 0.5f, 0), Vary(greenB, seed, i + 900, 0.08f));
        }
        ledges = new Vector3[2];
        int found = 0;
        for (int l = L - 3; l >= 1 && found < 2; l--)
            if (green[l])
                ledges[found++] = ring[l + 1, (found * n / 2 + 2) % n];
        while (found < 2)
            ledges[found++] = ring[L / 2, found * 3 % n];
        return top;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Ground clutter.

    private static void Flowers(Mesh3D m, Color head, Color head2, int seed)
    {
        Tuft(m, Vector3.Zero, 3, 0.3f, 0.05f, 0.7f, LeafMid, LeafFresh, seed, 0.5f);
        for (int i = 0; i < 4; i++)
        {
            float a = Mathf.Tau * (i + 0.5f * H(seed, i + 10)) / 4;
            Vector3 b = Dir(a) * (0.08f + 0.2f * H(seed, i + 20));
            Vector3 top = b + Dir(a) * 0.08f + V(0, 0.35f + 0.2f * H(seed, i + 30), 0);
            Vector3 s = Dir(a + Mathf.Pi / 2) * 0.015f;
            Blade2(m, b - s, b + s, top, LeafDeep, 0.6f);
            Color c = i % 2 == 0 ? head : head2;
            float r = 0.09f;
            float ra = H(seed, i + 40) * Mathf.Tau;
            Vector3 p0 = top + Dir(ra) * r, p1 = top + Dir(ra + 2.094f) * r, p2 = top + Dir(ra + 4.189f) * r;
            Vector3 q0 = top + Dir(ra + 1.047f) * r, q1 = top + Dir(ra + 3.142f) * r, q2 = top + Dir(ra + 5.236f) * r;
            m.TriFacing(p0, p1, p2, Vector3.Up, c, 0.6f);
            m.TriFacing(q0 + V(0, 0.01f, 0), q1 + V(0, 0.01f, 0), q2 + V(0, 0.01f, 0), Vector3.Up, c.Lightened(0.1f), 0.6f);
        }
    }

    /// <summary>Fern: six arching fronds, each folded at its widest point.</summary>
    private static void Fern(Mesh3D m)
    {
        for (int i = 0; i < 6; i++)
        {
            float a = Mathf.Tau * (i + 0.4f * H(611, i)) / 6;
            Vector3 o = Dir(a), s = Dir(a + Mathf.Pi / 2);
            float len = 0.7f + 0.3f * H(612, i);
            Vector3 mid = o * len * 0.45f + V(0, 0.35f, 0), tip = o * len + V(0, 0.08f, 0);
            Color c = Vary(i % 2 == 0 ? LeafDeep : LeafMid, 613, i, 0.06f);
            m.TriFacing(V(0, 0.02f, 0), mid - s * 0.14f, mid + s * 0.14f, Vector3.Up, c, 0.5f);
            m.TriFacing(mid - s * 0.14f, tip, mid + s * 0.14f, Vector3.Up, c.Lightened(0.06f), 0.6f);
        }
    }

    /// <summary>Lingzhi: lacquer-red kidney caps with gold rims on short stalks, faintly glowing.</summary>
    private static void Lingzhi(Mesh3D m)
    {
        Vector3[] at = { V(0, 0.18f, 0), V(0.22f, 0.1f, 0.15f), V(-0.12f, 0.08f, 0.2f) };
        float[] rs = { 0.24f, 0.17f, 0.12f };
        for (int i = 0; i < 3; i++)
        {
            Vector3 c = at[i];
            float a0 = H(621, i) * Mathf.Tau;
            Blade2(m, V(c.X - 0.02f, 0, c.Z), V(c.X + 0.02f, 0, c.Z), c, Hex(0x5a2a1a), 0, 0.2f);
            Vector3 prev = c + Dir(a0) * rs[i];
            for (int k = 1; k <= (i == 2 ? 3 : 5); k++)
            {
                Vector3 next = c + Dir(a0 + k * 0.75f) * rs[i] + V(0, -0.02f, 0);
                m.TriFacing(c + V(0, 0.04f, 0), prev, next, Vector3.Up, k % 2 == 0 ? Hex(0x8a2a1e) : Hex(0xa03a24), 0, 0.4f);
                prev = next;
            }
            if (i < 2)
                m.TriFacing(c + Dir(a0 + 1.5f) * rs[i] * 1.12f, c + Dir(a0 + 0.8f) * rs[i] * 1.12f, c + Dir(a0 + 1.2f) * rs[i] * 0.8f + V(0, 0.02f, 0), Vector3.Up, Hex(0xd8a040), 0, 0.5f);
        }
    }

    /// <summary>A lotus pad: a cupped fan with the leaf's notch, lying on the water (y = 0).</summary>
    private static void LotusPad(Mesh3D m, Vector3 c, float r, Color col, int seed)
    {
        const int n = 6;
        float a0 = H(seed, 1) * Mathf.Tau;
        Vector3 ctr = c + V(0, 0.03f, 0);
        for (int i = 0; i < n - 1; i++)
        {
            Vector3 p = c + Dir(a0 + Mathf.Tau * i / n) * r + V(0, 0.07f + 0.04f * H(seed, i), 0);
            Vector3 q = c + Dir(a0 + Mathf.Tau * (i + 1) / n) * r + V(0, 0.07f + 0.04f * H(seed, i + 1), 0);
            m.TriFacing(ctr, p, q, Vector3.Up, Vary(col, seed, i, 0.07f), 0.15f);
        }
    }

    /// <summary>Lotus: a pink flower of two petal rings and a gold seed head, beside its pad and a closed bud.</summary>
    private static void Lotus(Mesh3D m)
    {
        LotusPad(m, V(0.5f, 0, 0.2f), 0.6f, Hex(0x4f8f5e), 731);
        Vector3 c = V(0, 0.32f, 0);
        for (int i = 0; i < 6; i++)
        {
            float a = Mathf.Tau * i / 6;
            Vector3 o = Dir(a), s = Dir(a + Mathf.Pi / 2);
            m.TriFacing(c - s * 0.09f, c + s * 0.09f, c + o * 0.26f + V(0, 0.2f, 0), o + Vector3.Up, i % 2 == 0 ? PeachDeep : Peach, 0.2f);
        }
        for (int i = 0; i < 5; i++)
        {
            float a = Mathf.Tau * i / 5 + 0.3f;
            Vector3 o = Dir(a), s = Dir(a + Mathf.Pi / 2);
            m.TriFacing(c - s * 0.06f + V(0, 0.03f, 0), c + s * 0.06f + V(0, 0.03f, 0), c + o * 0.12f + V(0, 0.28f, 0), o + Vector3.Up, Hex(0xf6d0da), 0.2f);
        }
        m.TriFacing(c + V(-0.05f, 0.14f, -0.04f), c + V(0.05f, 0.14f, -0.04f), c + V(0, 0.14f, 0.06f), Vector3.Up, Hex(0xe6c94a), 0.2f);
        m.TriFacing(c + V(-0.05f, 0.14f, 0.04f), c + V(0, 0.14f, -0.06f), c + V(0.05f, 0.14f, 0.04f), Vector3.Up, Hex(0xd8b040), 0.2f);
        Vector3 bud = V(-0.45f, 0.45f, -0.3f);
        Blade2(m, V(-0.46f, 0, -0.3f), V(-0.43f, 0, -0.3f), bud, Hex(0x4f7a48), 0.3f);
        for (int i = 0; i < 3; i++)
        {
            Vector3 o = Dir(i * 2.094f) * 0.07f;
            m.TriFacing(bud + o, bud + Dir(i * 2.094f + 2.094f) * 0.07f, bud + V(0, 0.2f, 0), o, PeachDeep, 0.3f);
        }
    }

    /// <summary>Reeds: tall leaning double-sided blades with two cattail heads.</summary>
    private static void Reeds(Mesh3D m)
    {
        Tuft(m, Vector3.Zero, 6, 2.0f, 0.05f, 0.2f, Hex(0x8a8a4a), Hex(0x9a9a5a), 741, 0.8f, spread: 0.35f);
        Limb(m, V(0.1f, 1.6f, 0.05f), V(0.16f, 2.05f, 0.08f), 0.06f, 0.05f, 3, Hex(0x6a4a2e), 0.8f, 742);
        Limb(m, V(-0.2f, 1.3f, 0.1f), V(-0.26f, 1.7f, 0.12f), 0.055f, 0.045f, 3, Hex(0x5a3e26), 0.8f, 743);
    }

    private static void Leaves(Mesh3D m)
    {
        Color[] cols = { MapleRed, GinkgoGold, Hex(0x9a6a3a), MapleOrange };
        for (int i = 0; i < 10; i++)
        {
            float a = H(751, i) * Mathf.Tau, d = 0.8f * MathF.Sqrt(H(752, i));
            Vector3 p = Dir(a) * d + V(0, 0.03f + 0.03f * H(753, i), 0);
            float rot = H(754, i) * Mathf.Tau;
            m.TriFacing(p + Dir(rot) * 0.12f, p + Dir(rot + 2.3f) * 0.09f + V(0, 0.02f, 0), p + Dir(rot + 4.0f) * 0.09f, Vector3.Up, cols[i % 4], 0.1f);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Geometry helpers.

    private static Vector3 V(float x, float y, float z) => new(x, y, z);
    private static float H(int s, int i) => Mesh3D.Hash(s, i);
    private static Vector3 Dir(float a) => new(MathF.Cos(a), 0, MathF.Sin(a));

    private static Color Vary(Color c, int s, int i, float amt = 0.07f)
    {
        float h = H(s, i) * 2f - 1f;
        return h > 0 ? c.Lightened(h * amt) : c.Darkened(-h * amt);
    }

    /// <summary>
    /// One brush dot: a flat faceted lens (a shallow pyramid above, a shallower one below, a wavy rim). Tops vary in
    /// shade facet by facet; undersides go dark and cool. <paramref name="star"/> cuts the rim into points (maple).
    /// 2 x sides triangles (4 x sides when starred).
    /// </summary>
    private static void Tier(Mesh3D m, Vector3 c, float r, float up, float down, int sides, Color col, int seed,
        float sway = 0.5f, float glow = 0f, float squash = 1f, float star = 0f, float rough = 0.3f)
    {
        int n = star > 0 ? sides * 2 : sides;
        Span<Vector3> ring = stackalloc Vector3[n];
        float rot = H(seed, 99) * Mathf.Tau;
        for (int i = 0; i < n; i++)
        {
            float a = rot + Mathf.Tau * i / n;
            float rr = r * (1f - rough * 0.5f + rough * H(seed, i));
            if (star > 0 && (i & 1) == 1)
                rr *= 1f - star;
            ring[i] = c + new Vector3(MathF.Cos(a) * rr, (H(seed, i + 40) - 0.5f) * up * 0.5f, MathF.Sin(a) * rr * squash);
        }
        Vector3 top = c + new Vector3((H(seed, 80) - 0.5f) * r * 0.3f, up, (H(seed, 81) - 0.5f) * r * 0.3f);
        Vector3 bot = c + new Vector3(0, -down, 0);
        Vector3 inTop = c - new Vector3(0, MathF.Max(down, r * 0.15f), 0), inBot = c + new Vector3(0, MathF.Max(up, r * 0.15f), 0);
        Color under = col.Darkened(0.3f).Lerp(DeepAzurite, 0.15f);
        for (int i = 0; i < n; i++)
        {
            Vector3 a = ring[i], b = ring[(i + 1) % n];
            m.TriFacing(top, a, b, (top + a + b) / 3f - inTop, Vary(col, seed, i + 200), sway, glow);
            if (down > 0.001f)
                m.TriFacing(bot, b, a, (bot + a + b) / 3f - inBot, under, sway * 0.8f, glow * 0.5f);
        }
    }

    /// <summary>A tapering limb of <paramref name="sides"/> faces from a to b (r1 = 0 ends in a point). 2 x sides triangles.</summary>
    private static void Limb(Mesh3D m, Vector3 a, Vector3 b, float r0, float r1, int sides, Color col, float sway = 0f, int seed = 0, float glow = 0f)
    {
        Vector3 d = b - a;
        float len = d.Length();
        if (len < 1e-4f)
            return;
        d /= len;
        Vector3 u = MathF.Abs(d.Y) < 0.95f ? d.Cross(Vector3.Up).Normalized() : d.Cross(Vector3.Right).Normalized();
        Vector3 v = d.Cross(u);
        float rot = H(seed, 7) * Mathf.Tau;
        Vector3 mid = (a + b) * 0.5f;
        for (int i = 0; i < sides; i++)
        {
            float a0 = rot + Mathf.Tau * i / sides, a1 = rot + Mathf.Tau * (i + 1) / sides;
            Vector3 e0 = u * MathF.Cos(a0) + v * MathF.Sin(a0), e1 = u * MathF.Cos(a1) + v * MathF.Sin(a1);
            Vector3 p0 = a + e0 * r0, p1 = a + e1 * r0, q0 = b + e0 * r1, q1 = b + e1 * r1;
            Color c = i % 2 == 0 ? col : col.Darkened(0.07f);
            Vector3 o = (e0 + e1) * 0.5f;
            m.TriFacing(p0, p1, q1, o, c, sway, glow);
            if (r1 > 0.0005f)
                m.TriFacing(p0, q1, q0, o, c, sway, glow);
        }
    }

    /// <summary>A crooked limb through the points, each stretch tapering from one radius to the next.</summary>
    private static void Path(Mesh3D m, Vector3[] p, float[] r, int sides, Color col, int seed, float sway = 0f, float glow = 0f)
    {
        for (int i = 0; i + 1 < p.Length; i++)
            Limb(m, p[i], p[i + 1], r[i], r[i + 1], sides, Vary(col, seed, i, 0.05f), sway * (1 + i), seed * 7 + i, glow);
    }

    /// <summary>A faceted spindle (cypress): rings at heights ys with radii rs (0 = apex), alternate rings turned a half step.</summary>
    private static void Spindle(Mesh3D m, Vector3 at, float[] ys, float[] rs, int n, Vector3 lean, Color col, int seed, float sway)
    {
        int L = ys.Length;
        float topY = ys[L - 1];
        var ring = new Vector3[L, n];
        var ctr = new Vector3[L];
        for (int l = 0; l < L; l++)
        {
            float t = ys[l] / topY;
            ctr[l] = at + new Vector3(0, ys[l], 0) + lean * t * t;
            float rot = H(seed, 3) * Mathf.Tau + (l % 2) * Mathf.Pi / n;
            for (int i = 0; i < n; i++)
                ring[l, i] = ctr[l] + Dir(rot + Mathf.Tau * i / n) * rs[l] * (0.9f + 0.2f * H(seed, l * 11 + i));
        }
        for (int l = 0; l < L - 1; l++)
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                Vector3 axis = (ctr[l] + ctr[l + 1]) * 0.5f;
                float s = sway * (0.4f + (float)l / L);
                Color c = Vary(col, seed, l * 17 + i + 300, 0.08f);
                if (rs[l + 1] <= 0f)
                {
                    m.TriFacing(ring[l, i], ring[l, j], ctr[l + 1], (ring[l, i] + ring[l, j]) * 0.5f - axis, c.Lightened(0.05f), s);
                    continue;
                }
                Vector3 a = ring[l, i], b = ring[l, j], cc = ring[l + 1, j], d = ring[l + 1, i];
                m.TriFacing(a, b, cc, (a + b + cc) / 3f - axis, c, s);
                m.TriFacing(a, cc, d, (a + cc + d) / 3f - axis, c.Lightened(0.04f), s);
            }
        Vector3 under = ctr[0] - new Vector3(0, 0.3f, 0);
        for (int i = 0; i < n; i++)
            m.TriFacing(under, ring[0, i], ring[0, (i + 1) % n], Vector3.Down, col.Darkened(0.3f), 0);
    }

    /// <summary>
    /// One spruce skirt: a jagged, drooping rim (alternate points pulled in and up), a zigzag band and a cone top.
    /// With snow the band's upper teeth and the top are white. 4 x n triangles (n even).
    /// </summary>
    private static void Skirt(Mesh3D m, Vector3 c, float R, float h, int n, Color col, int seed, float sway, Color? snow)
    {
        Span<Vector3> ring = stackalloc Vector3[n];
        Span<Vector3> mid = stackalloc Vector3[n];
        float rot = H(seed, 5) * Mathf.Tau;
        for (int i = 0; i < n; i++)
        {
            float a = rot + Mathf.Tau * i / n;
            bool outer = (i & 1) == 0;
            float rr = R * (outer ? 1f : 0.78f) * (0.9f + 0.2f * H(seed, i));
            ring[i] = c + Dir(a) * rr + new Vector3(0, outer ? -h * 0.18f : 0, 0);
            mid[i] = c + Dir(a + Mathf.Pi / n) * R * 0.48f + new Vector3(0, h * 0.45f, 0);
        }
        Vector3 apex = c + new Vector3(0, h, 0), under = c + new Vector3(0, h * 0.12f, 0);
        Color band = col, teeth = snow ?? col.Lightened(0.05f), cap = snow ?? col.Lightened(0.1f);
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            Vector3 c1 = (ring[i] + ring[j] + mid[i]) / 3f, c2 = (mid[i] + ring[j] + mid[j]) / 3f, c3 = (apex + mid[i] + mid[j]) / 3f;
            m.TriFacing(ring[i], ring[j], mid[i], c1 - new Vector3(c.X, c1.Y - h, c.Z), Vary(band, seed, i + 20, 0.06f), sway);
            m.TriFacing(mid[i], ring[j], mid[j], c2 - new Vector3(c.X, c2.Y - h, c.Z), snow.HasValue ? Vary(teeth, seed, i + 40, 0.03f) : teeth, sway);
            m.TriFacing(apex, mid[i], mid[j], c3 - new Vector3(c.X, c3.Y - h, c.Z), snow.HasValue ? cap : Vary(cap, seed, i + 60, 0.05f), sway);
            Vector3 c4 = (under + ring[i] + ring[j]) / 3f;
            m.TriFacing(under, ring[j], ring[i], c4 - new Vector3(c.X, c4.Y + h, c.Z), col.Darkened(0.3f), sway);
        }
    }

    /// <summary>
    /// An angular stone: a buried foot ring, a bulging middle ring, a shoulder ring and a peaked cap, each ring turned
    /// so the facets cross. Moss greens the cap and some shoulders; glowFrac marks faces as embers. 5 x sides triangles.
    /// </summary>
    private static void Stone(Mesh3D m, Vector3 at, float r, float h, int sides, Color col, int seed,
        Vector3 lean = default, Color? moss = null, float glowFrac = 0f)
    {
        Span<Vector3> r0 = stackalloc Vector3[sides];
        Span<Vector3> r1 = stackalloc Vector3[sides];
        Span<Vector3> r2 = stackalloc Vector3[sides];
        float rot = H(seed, 9) * Mathf.Tau;
        for (int i = 0; i < sides; i++)
        {
            float a = rot + Mathf.Tau * (i + (H(seed, i) - 0.5f) * 0.5f) / sides;
            r0[i] = at + Dir(a) * r * (0.85f + 0.25f * H(seed, i + 10)) + new Vector3(0, -0.12f * h, 0);
            r1[i] = at + Dir(a + 0.3f) * r * (1.0f + 0.25f * H(seed, i + 20)) + new Vector3(0, h * (0.3f + 0.2f * H(seed, i + 30)), 0) + lean * 0.4f;
            r2[i] = at + Dir(a + 0.1f) * r * (0.45f + 0.25f * H(seed, i + 40)) + new Vector3(0, h * (0.75f + 0.15f * H(seed, i + 50)), 0) + lean * 0.85f;
        }
        Vector3 top = at + new Vector3((H(seed, 60) - 0.5f) * r * 0.3f, h, (H(seed, 61) - 0.5f) * r * 0.3f) + lean;
        Vector3 inner = at + new Vector3(0, h * 0.4f, 0) + lean * 0.45f;
        Color mossC = moss ?? col;
        for (int i = 0; i < sides; i++)
        {
            int j = (i + 1) % sides;
            bool ember = glowFrac > 0 && H(seed, i + 70) < glowFrac;
            Color c0 = Vary(col.Darkened(0.06f), seed, i + 80, 0.08f);
            m.QuadFacing(r0[i], r0[j], r1[j], r1[i], (r0[i] + r0[j] + r1[i] + r1[j]) / 4f - inner, ember ? Ember.Darkened(0.25f) : c0, 0, ember ? 0.8f : 0f);
            Color c1 = moss.HasValue && H(seed, i + 90) > 0.55f ? Vary(mossC, seed, i + 95, 0.08f) : Vary(col, seed, i + 100, 0.08f);
            m.QuadFacing(r1[i], r1[j], r2[j], r2[i], (r1[i] + r1[j] + r2[i] + r2[j]) / 4f - inner, c1);
            Color c2 = moss.HasValue ? Vary(mossC.Lightened(0.05f), seed, i + 110, 0.08f) : col.Lightened(0.08f);
            m.TriFacing(top, r2[i], r2[j], (top + r2[i] + r2[j]) / 3f - inner, c2);
        }
    }

    /// <summary>A small stone: a four-sided low pyramid with an off-centre peak. 4 triangles.</summary>
    private static void Pebble(Mesh3D m, Vector3 at, float r, float h, Color col, int seed, bool glowFace = false)
    {
        Vector3 top = at + new Vector3((H(seed, 1) - 0.5f) * r * 0.6f, h, (H(seed, 2) - 0.5f) * r * 0.6f);
        float rot = H(seed, 3) * Mathf.Tau;
        for (int i = 0; i < 4; i++)
        {
            Vector3 p = at + Dir(rot + i * Mathf.Pi / 2) * r * (0.8f + 0.4f * H(seed, i + 4)) + new Vector3(0, -0.03f, 0);
            Vector3 q = at + Dir(rot + (i + 1) * Mathf.Pi / 2) * r * (0.8f + 0.4f * H(seed, (i + 1) % 4 + 4)) + new Vector3(0, -0.03f, 0);
            bool glow = glowFace && i == 0;
            m.TriFacing(top, p, q, (top + p + q) / 3f - at, glow ? Ember : Vary(col, seed, i + 10, 0.1f), 0, glow ? 1f : 0f);
        }
    }

    /// <summary>A glowing bud: an octahedron. 8 triangles.</summary>
    private static void Orb(Mesh3D m, Vector3 c, float r, float h, Color col, float glow)
    {
        for (int i = 0; i < 4; i++)
        {
            Vector3 p = c + Dir(i * Mathf.Pi / 2) * r, q = c + Dir((i + 1) * Mathf.Pi / 2) * r;
            m.TriFacing(c + new Vector3(0, h, 0), p, q, (p + q) * 0.5f - c + Vector3.Up * 0.1f, col.Lightened(0.1f), 0.3f, glow);
            m.TriFacing(c - new Vector3(0, h * 0.6f, 0), p, q, (p + q) * 0.5f - c - Vector3.Up * 0.1f, col.Darkened(0.1f), 0.3f, glow);
        }
    }

    /// <summary>A blade seen from both sides (two triangles).</summary>
    private static void Blade2(Mesh3D m, Vector3 a, Vector3 b, Vector3 tip, Color col, float sway, float glow = 0f)
    {
        m.Tri(a, b, tip, col, sway, glow);
        m.Tri(a, tip, b, col.Darkened(0.1f), sway, glow);
    }

    /// <summary>A fanned clump of crisp double-sided blades leaning outward. 2 x count triangles.</summary>
    private static void Tuft(Mesh3D m, Vector3 c, int count, float h, float w, float lean, Color col, Color col2, int seed,
        float sway = 0.7f, float spread = 0.1f, float glow = 0f)
    {
        for (int i = 0; i < count; i++)
        {
            float a = Mathf.Tau * (i + H(seed, i) * 0.6f) / count;
            Vector3 o = Dir(a), s = Dir(a + Mathf.Pi / 2);
            Vector3 b = c + o * spread * H(seed, i + 20);
            float hh = h * (0.6f + 0.5f * H(seed, i + 40));
            Vector3 tip = b + o * (lean * hh * (0.6f + 0.8f * H(seed, i + 60))) + new Vector3(0, hh, 0);
            Blade2(m, b - s * w, b + s * w, tip, Vary(i % 2 == 0 ? col : col2, seed, i + 80, 0.08f), sway, glow);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Kinds: size, class, reach.

    public static bool IsClutter(K k) => k >= K.Grass && k < K.Count;

    private static bool IsTree(K k) => k < K.Bush;

    /// <summary>Whether the kind darkens the ground under it (leafy crowns, shrubs and the karst).</summary>
    public static bool CastsShade(K k) => k switch
    {
        K.DeadTree or K.DeadTreeB or K.Saxaul or K.Tamarisk => false,
        K.Bush or K.BushB or K.Azalea or K.Pillar or K.KarstHill => true,
        _ => IsTree(k),
    };

    /// <summary>How far away (metres) instances still draw; 0 = always.</summary>
    public static float ViewRange(K k) => k switch
    {
        K.Pillar or K.KarstHill => 0f,
        K.ScholarRock => 1400f,
        _ when IsClutter(k) => 250f,
        _ when IsTree(k) => 2600f,
        _ => 700f,
    };

    /// <summary>How big an instance is (uniform scale on the unit mesh, which is built at life size) from a 0..1 roll.</summary>
    public static float Scale(K k, float r) => k switch
    {
        K.Camphor or K.Banyan => 0.85f + 0.55f * r,
        K.Pine or K.PineB or K.UmbrellaPine => 0.8f + 0.6f * r,
        K.RidgePine => 0.7f + 0.6f * r,
        K.Spruce or K.SnowSpruce or K.SnowSpruceB => 0.75f + 0.6f * r,
        K.Cypress or K.CypressB => 0.8f + 0.5f * r,
        K.DeadTree or K.DeadTreeB => 0.7f + 0.6f * r,
        K.SpiritTree or K.SpiritTreeB => 0.9f + 0.6f * r,
        K.Tamarisk or K.Saxaul => 0.7f + 0.5f * r,
        K.Bamboo or K.BambooB => 0.8f + 0.45f * r,
        K.Willow or K.WillowB => 0.85f + 0.4f * r,
        _ when IsTree(k) => 0.8f + 0.5f * r,
        K.Rock => 0.6f + 1.8f * r * r,
        K.RockB => 0.7f + 1.2f * r * r,
        K.RockC => 0.6f + 1.4f * r * r,
        K.RedRock => 0.6f + 1.5f * r * r,
        K.ScholarRock => 0.8f + 1.2f * r,
        K.Crystal or K.Spike or K.SpikeB => 0.7f + 1.0f * r,
        K.Stump or K.Bones => 0.8f + 0.5f * r,
        K.Pillar => 0.75f + 1.5f * r,
        K.KarstHill => 0.8f + 1.2f * r,
        K.LotusLeaf => 0.9f + 0.8f * r,
        K.Pebbles => 0.8f + 1.2f * r,
        K.Reeds => 0.8f + 0.5f * r,
        _ when IsClutter(k) => 0.8f + 0.6f * r,
        _ => 0.7f + 0.7f * r,
    };

    // ---------------------------------------------------------------------------------------------------------
    // Where things grow.

    /// <summary>What the land is like at one spot, for choosing growth.</summary>
    public readonly record struct Site(
        Ground Ground, float Y, float Slope /*0 flat .. 1 vertical*/, float Crest /*0..1 ridge-ness*/,
        float Moist /*0..1 slow noise*/, float Grove /*-1..1 slow clustering noise*/, float TownM /*metres to nearest settlement edge*/,
        float RoadM /*metres to nearest road*/, float WaterM /*metres to the shore; 0 on water*/, float SpiritM /*metres to nearest spirit vein, sect gate or secret realm*/,
        float Danger /*0..1 danger of the nearest place*/, LocationType? Near /*type of nearest place within 300 m*/);

    private static readonly K[] Broadleaves = { K.Broadleaf, K.BroadleafB, K.BroadleafDark };
    private static readonly K[] Shrubs = { K.Bush, K.BushB, K.Azalea, K.Bush };
    private static readonly K[] HuangshanPines = { K.Pine, K.PineB, K.Pine, K.RidgePine };
    private static readonly K[] Rocks = { K.Rock, K.RockB, K.RockC };
    private static readonly K[] Deads = { K.DeadTree, K.DeadTreeB };

    private static K From(K[] pool, float r) => pool[Math.Clamp((int)(r * pool.Length), 0, pool.Length - 1)];
    private static float Clamp01(float x) => Math.Clamp(x, 0f, 1f);
    private static float Frac(float x) => x - MathF.Floor(x);
    private static K Either(float r, K a, K b) => r < 0.5f ? a : b;

    /// <summary>
    /// The tree, shrub, stone or landform for a spot on the ~6 m grid. <paramref name="roll"/> and
    /// <paramref name="roll2"/> are independent 0..1 rolls; Density is the chance the spot is filled (roll a third
    /// number against it).
    /// </summary>
    public static (K Kind, float Density) Tree(in Site s, float roll, float roll2)
    {
        if (s.WaterM <= 0f || s.TownM < 10f || s.RoadM < 4f)
            return (K.Bush, 0f);
        float r3 = Frac(roll * 13.7f + roll2 * 7.3f + 0.11f);
        (K kind, float d) = Choose(s, roll, roll2, r3);
        if (d <= 0f)
            return (kind, 0f);

        bool tree = IsTree(kind);
        // Danger blights the wood: dead and twisted trees in place of the living, no blossom.
        if (s.Danger > 0.45f && tree && kind is not (K.SpiritTree or K.SpiritTreeB))
        {
            if (r3 < (s.Danger - 0.4f) * 0.9f)
                kind = Either(roll, K.DeadTree, K.DeadTreeB);
            else if (s.Danger > 0.55f && kind is K.Blossom or K.BlossomWhite or K.Plum)
                kind = K.BroadleafDark;
        }
        if (s.Danger > 0.55f && kind == K.Azalea)
            kind = K.BushB;

        // Karst and big stones need room: never across a road, a town or the water's edge.
        if (kind is K.Pillar or K.KarstHill && (s.RoadM < 32f || s.TownM < 60f || s.WaterM < 12f))
            return (kind, 0f);
        // Cliffs hold few trees; the 4–6 m strip by a road stays thin.
        if (kind is not (K.Pillar or K.KarstHill))
        {
            if (s.Slope > 0.85f)
                d *= tree && kind is not (K.Pine or K.PineB or K.RidgePine) ? 0.1f : 0.4f;
            else
                d *= 1f - 0.35f * s.Slope;
            if (s.RoadM < 6f)
                d *= 0.4f;
        }
        return (kind, Math.Clamp(d, 0f, 1f));
    }

    private static (K, float) Choose(in Site s, float roll, float roll2, float r3)
    {
        Ground g = s.Ground;
        switch (g)
        {
            case Ground.Desert: return Desert(s, roll, r3);
            case Ground.Ash: return Ash(s, roll, r3);
            case Ground.Nether: return Nether(s, roll, r3);
            case Ground.Demon: return Demon(s, roll, r3);
        }

        bool sect = s.Near == LocationType.SectGate && s.TownM < 160f;

        // Spirit ground: spirit trees, crystals and strange stones gather round veins and realms.
        if (s.SpiritM < 140f && !sect)
        {
            float k = Clamp01(1f - s.SpiritM / 140f);
            // A spirit site colours the ground near it; only its heart is a spirit wood.
            if (roll2 < 0.02f + 0.16f * k * k)
            {
                K kind = roll < 0.4f ? (s.Near == LocationType.SecretRealm ? K.SpiritTreeB : K.SpiritTree)
                    : roll < 0.55f ? K.SpiritTreeB
                    : roll < 0.75f && s.SpiritM < 90f ? K.Crystal
                    : roll < 0.85f ? K.ScholarRock
                    : K.UmbrellaPine;
                return (kind, 0.2f + 0.35f * k);
            }
        }

        // Sect grounds: manicured pines, cypress, ginkgo and plum.
        if (sect)
        {
            K kind = roll < 0.28f ? K.UmbrellaPine
                : roll < 0.5f ? Either(r3, K.Cypress, K.CypressB)
                : roll < 0.64f ? K.Pine
                : roll < 0.77f ? K.Ginkgo
                : roll < 0.9f ? K.Plum
                : roll < 0.95f ? K.ScholarRock
                : K.SpiritTree;
            return (kind, s.TownM < 50f ? 0.3f : 0.5f);
        }

        // Towns and estates: orchards of peach and plum, ginkgo, bamboo, willows by the water.
        if (s.Near is LocationType.MortalTown or LocationType.City or LocationType.ClanEstate && s.TownM < 90f && g is not Ground.Snow)
        {
            if (s.WaterM < 35f && roll2 < 0.6f)
                return (Either(roll, K.Willow, K.WillowB), 0.55f);
            bool orchard = s.Grove > -0.1f;
            if (orchard && roll < 0.55f)
                return (roll2 < 0.45f ? K.Blossom : roll2 < 0.75f ? K.BlossomWhite : K.Plum, 0.55f);
            K kind = roll < 0.68f ? K.Ginkgo
                : roll < 0.8f ? (s.Moist > 0.4f ? Either(r3, K.Bamboo, K.BambooB) : K.Camphor)
                : roll < 0.9f ? From(Shrubs, r3)
                : Either(r3, K.Broadleaf, K.Camphor);
            return (kind, orchard ? 0.45f : 0.22f);
        }

        // Roads lined with willow (wet) or cypress (dry) at 6–12 m.
        if (s.RoadM >= 6f && s.RoadM < 12f && roll2 < 0.4f && g is not (Ground.Snow or Ground.Mountain))
        {
            bool wet = s.WaterM < 60f || s.Moist > 0.55f;
            return (wet ? Either(roll, K.Willow, K.WillowB) : roll < 0.7f ? Either(r3, K.Cypress, K.CypressB) : K.Ginkgo, 0.6f);
        }

        return g switch
        {
            Ground.Forest => Forest(s, roll, roll2, r3),
            Ground.Grass => Grassland(s, roll, roll2, r3),
            Ground.Hills => Hills(s, roll, roll2, r3),
            Ground.Mountain => Mountain(s, roll, roll2, r3),
            Ground.Snow => SnowLand(s, roll, r3),
            Ground.Jade => JadeLand(s, roll, roll2, r3),
            Ground.Marsh => Marsh(s, roll, r3),
            Ground.Lake => Lakeshore(s, roll, roll2, r3),
            Ground.Isle => Isle(s, roll, roll2, r3),
            _ => (K.Bush, 0f),
        };
    }

    private static (K, float) Forest(in Site s, float roll, float roll2, float r3)
    {
        if (s.Grove < -0.55f)
            return (r3 < 0.6f ? From(Shrubs, roll) : From(Broadleaves, roll), 0.12f);
        float d = s.Grove < -0.35f ? 0.45f : 0.86f + 0.09f * Clamp01(s.Grove * 2f);
        if (s.Crest > 0.6f)
            return (roll < 0.7f ? From(HuangshanPines, r3) : K.UmbrellaPine, d * 0.8f);
        if (s.Moist > 0.62f && roll2 < (s.Moist - 0.55f) * 2.2f)
            return (Either(r3, K.Bamboo, K.BambooB), d);
        if (roll2 > 0.9f)
            return (From(Shrubs, roll), d);
        // Each patch of the wood has a leading species.
        float pocket = Frac(s.Grove * 2.7f + s.Moist * 1.9f + 0.3f);
        if (pocket < 0.22f)
            return (roll < 0.6f ? Either(r3, K.Maple, K.MapleB) : From(Broadleaves, r3), d);
        if (pocket < 0.45f)
            return (roll < 0.5f ? (s.Moist > 0.5f && r3 < 0.5f ? K.Banyan : K.Camphor) : roll < 0.85f ? From(Broadleaves, r3) : K.Ginkgo, d);
        if (pocket < 0.75f)
            return (roll < 0.78f ? From(Broadleaves, r3) : roll < 0.9f ? K.Camphor : K.Maple, d);
        return (roll < 0.35f ? From(HuangshanPines, r3) : roll < 0.6f ? Either(r3, K.Cypress, K.CypressB) : roll < 0.75f ? K.UmbrellaPine : From(Broadleaves, r3), d);
    }

    private static (K, float) Grassland(in Site s, float roll, float roll2, float r3)
    {
        if (s.WaterM < 30f && roll2 < 0.6f)
            return (Either(roll, K.Willow, K.WillowB), 0.45f);
        if (s.Grove > 0.3f)
        {
            float d = 0.6f + 0.3f * Clamp01((s.Grove - 0.3f) * 3f);
            if (s.Moist > 0.65f && roll2 < 0.35f)
                return (Either(r3, K.Bamboo, K.BambooB), d);
            K kind = roll < 0.48f ? From(Broadleaves, r3)
                : roll < 0.63f ? K.Camphor
                : roll < 0.76f ? Either(r3, K.Maple, K.MapleB)
                : roll < 0.84f ? Either(r3, K.Blossom, K.Plum)
                : From(Shrubs, r3);
            return (kind, d);
        }
        if (s.Grove > 0.1f)
            return (roll < 0.55f ? From(Shrubs, r3) : roll < 0.85f ? From(Broadleaves, r3) : K.Camphor, 0.3f);
        K lone = roll < 0.25f ? K.Camphor
            : roll < 0.45f ? From(Broadleaves, r3)
            : roll < 0.55f ? K.UmbrellaPine
            : roll < 0.65f ? Either(r3, K.Blossom, K.Plum)
            : roll < 0.9f ? From(Shrubs, r3)
            : From(Rocks, r3);
        return (lone, 0.07f);
    }

    private static (K, float) Hills(in Site s, float roll, float roll2, float r3)
    {
        if (s.Crest > 0.6f)
            return (roll < 0.85f ? From(HuangshanPines, r3) : K.UmbrellaPine, 0.5f);
        if (s.Slope > 0.6f)
            return (roll < 0.3f ? From(Rocks, r3) : From(HuangshanPines, r3), 0.35f);
        if (s.Moist > 0.6f && s.Slope > 0.15f && roll2 < 0.45f)
            return (Either(r3, K.Bamboo, K.BambooB), 0.7f);
        if (s.Grove > 0.1f)
        {
            K kind = roll < 0.3f ? Either(r3, K.Pine, K.PineB)
                : roll < 0.6f ? Either(r3, K.Maple, K.MapleB)
                : roll < 0.85f ? From(Broadleaves, r3)
                : roll < 0.9f ? K.UmbrellaPine
                : From(Shrubs, r3);
            return (kind, 0.7f);
        }
        K open = roll < 0.35f ? From(Shrubs, r3)
            : roll < 0.6f ? Either(r3, K.Pine, K.PineB)
            : roll < 0.75f ? Either(r3, K.Maple, K.MapleB)
            : roll < 0.85f ? From(Rocks, r3)
            : From(Broadleaves, r3);
        return (open, 0.22f);
    }

    private static (K, float) Mountain(in Site s, float roll, float roll2, float r3)
    {
        float thin = Math.Clamp(1.15f - (s.Y - 120f) / 450f, 0.1f, 1f);
        if (s.Y > 420f || s.Slope > 0.8f)
            return (roll < 0.85f ? From(Rocks, r3) : roll < 0.93f ? K.RidgePine : K.ScholarRock, 0.12f);
        if (s.Crest > 0.55f || s.Slope > 0.5f)
        {
            K kind = roll < 0.4f ? K.Pine : roll < 0.65f ? K.PineB : roll < 0.88f ? K.RidgePine : From(Rocks, r3);
            return (kind, (0.45f + 0.2f * s.Crest) * thin);
        }
        if (s.Y > 300f)
            return (roll < 0.4f ? K.SnowSpruce : roll < 0.7f ? K.SnowSpruceB : roll < 0.82f ? K.Spruce : From(Rocks, r3), 0.4f * thin);
        K slope = roll < 0.3f ? Either(r3, K.Cypress, K.CypressB)
            : roll < 0.6f ? K.Spruce
            : roll < 0.85f ? Either(r3, K.Pine, K.PineB)
            : roll < 0.9f ? From(Shrubs, r3)
            : From(Rocks, r3);
        return (slope, 0.55f * thin * (s.Grove > 0f ? 1.25f : 0.8f));
    }

    private static (K, float) SnowLand(in Site s, float roll, float r3)
    {
        if (s.Y > 380f)
            return (From(Rocks, r3), 0.05f);
        float thin = Clamp01(1f - (s.Y - 150f) / 300f);
        K kind = roll < 0.45f ? K.SnowSpruce : roll < 0.8f ? K.SnowSpruceB : From(Rocks, r3);
        return (kind, (0.12f + 0.4f * thin) * (s.Grove > 0f ? 1.2f : 0.85f));
    }

    private static (K, float) JadeLand(in Site s, float roll, float roll2, float r3)
    {
        // Tower karst stands in loose clusters, more on rises; low karst hills between.
        float pillar = 0.006f + 0.02f * s.Crest + (s.Grove > 0.25f ? 0.008f : 0f);
        if (roll2 < pillar && s.Slope < 0.6f)
            return (K.Pillar, 1f);
        if (roll2 < pillar + 0.008f && s.Slope < 0.5f)
            return (K.KarstHill, 1f);
        if (s.Crest > 0.6f)
            return (roll < 0.8f ? From(HuangshanPines, r3) : K.UmbrellaPine, 0.55f);
        float d = s.Grove > 0f ? 0.65f : 0.35f;
        if (s.Moist > 0.55f && r3 < 0.4f)
            return (Either(roll, K.Bamboo, K.BambooB), 0.7f);
        K kind = roll < 0.25f ? Either(r3, K.Pine, K.PineB)
            : roll < 0.4f ? K.UmbrellaPine
            : roll < 0.65f ? From(Broadleaves, r3)
            : roll < 0.75f ? K.Camphor
            : roll < 0.8f ? K.SpiritTree
            : roll < 0.85f ? K.ScholarRock
            : From(Shrubs, r3);
        return (kind, d);
    }

    private static (K, float) Marsh(in Site s, float roll, float r3)
    {
        if (s.WaterM < 12f)
            return (Either(roll, K.MarshTree, K.Mangrove), 0.3f);
        K kind = roll < 0.35f ? K.MarshTree
            : roll < 0.45f ? K.Mangrove
            : roll < 0.7f ? Either(r3, K.Willow, K.WillowB)
            : roll < 0.9f ? Either(r3, K.Bush, K.BushB)
            : roll < 0.95f ? K.DeadTreeB
            : K.Banyan;
        return (kind, s.Grove > 0.1f ? 0.5f : 0.22f);
    }

    private static (K, float) Lakeshore(in Site s, float roll, float roll2, float r3)
    {
        if (s.WaterM < 30f)
            return (r3 < 0.15f ? K.BlossomWhite : Either(roll, K.Willow, K.WillowB), 0.55f);
        if (s.Moist > 0.6f && roll2 < 0.12f)
            return (Either(r3, K.Bamboo, K.BambooB), 0.6f);
        K kind = roll < 0.35f ? From(Broadleaves, r3)
            : roll < 0.5f ? Either(r3, K.Willow, K.WillowB)
            : roll < 0.65f ? K.Camphor
            : roll < 0.75f ? Either(r3, K.Blossom, K.BlossomWhite)
            : From(Shrubs, r3);
        return (kind, s.Grove > 0.1f ? 0.6f : 0.15f);
    }

    private static (K, float) Isle(in Site s, float roll, float roll2, float r3)
    {
        if (s.Crest > 0.55f)
            return (roll < 0.8f ? From(HuangshanPines, r3) : K.UmbrellaPine, 0.55f);
        K kind = roll < 0.3f ? Either(r3, K.Pine, K.PineB)
            : roll < 0.45f ? K.UmbrellaPine
            : roll < 0.55f ? K.SpiritTree
            : roll < 0.75f ? Either(r3, K.Blossom, K.Plum)
            : roll < 0.85f ? Either(r3, K.Bamboo, K.BambooB)
            : roll < 0.95f ? From(Shrubs, r3)
            : K.ScholarRock;
        return (kind, s.Grove > 0f ? 0.6f : 0.25f);
    }

    private static (K, float) Desert(in Site s, float roll, float r3)
    {
        if (s.WaterM < 60f || s.Moist > 0.7f)
            return (roll < 0.7f ? K.Tamarisk : K.Saxaul, 0.35f);
        K kind = roll < 0.35f ? K.Saxaul
            : roll < 0.55f ? K.Tamarisk
            : roll < 0.7f ? From(Deads, r3)
            : roll < 0.95f ? From(Rocks, r3)
            : K.Bones;
        return (kind, 0.045f);
    }

    private static (K, float) Ash(in Site s, float roll, float r3)
    {
        K kind = roll < 0.4f ? K.Stump
            : roll < 0.8f ? From(Deads, r3)
            : roll < 0.95f ? From(Rocks, r3)
            : K.Bones;
        return (kind, s.Grove > 0.15f ? 0.32f : 0.14f);
    }

    private static (K, float) Nether(in Site s, float roll, float r3)
    {
        K kind = roll < 0.5f ? From(Deads, r3)
            : roll < 0.65f ? K.Bones
            : roll < 0.85f ? From(Rocks, r3)
            : roll < 0.95f ? K.Crystal
            : K.SpiritTreeB;
        return (kind, s.Grove > 0.15f ? 0.22f : 0.12f);
    }

    private static (K, float) Demon(in Site s, float roll, float r3)
    {
        K kind = roll < 0.3f ? K.Spike
            : roll < 0.5f ? K.SpikeB
            : roll < 0.75f ? K.RedRock
            : roll < 0.9f ? K.DeadTreeB
            : K.Bones;
        return (kind, s.Grove > 0.15f ? 0.26f : 0.15f);
    }

    /// <summary>
    /// The ground clutter for a spot on the ~2.5 m grid (grass, flowers, ferns, herbs, lotus, reeds, pebbles,
    /// leaves). Lotus kinds come back for spots on the water (WaterM = 0): set them at the water level, y = 0.
    /// </summary>
    public static (K Kind, float Density) Clutter(in Site s, float roll, float roll2)
    {
        if (s.TownM < 6f || s.RoadM < 3f)
            return (K.Grass, 0f);
        float r3 = Frac(roll * 13.7f + roll2 * 7.3f + 0.37f);
        Ground g = s.Ground;
        bool wild = g is Ground.Snow or Ground.Desert or Ground.Ash or Ground.Nether or Ground.Demon;

        if (s.WaterM <= 0f)
        {
            bool still = g is Ground.Lake or Ground.Marsh || (s.Near == LocationType.SectGate && s.TownM < 120f);
            return still ? (roll2 < 0.75f ? K.LotusLeaf : K.Lotus, s.Grove > 0f ? 0.45f : 0.12f) : (K.LotusLeaf, 0f);
        }
        if (s.Slope > 0.75f)
            return (K.Pebbles, wild ? 0.05f : 0.1f);
        // Reeds stand in still, fresh water's edge; the sea's shore is sand and shingle.
        if (s.WaterM < 7f && !wild)
            return g is Ground.Lake or Ground.Marsh || s.Moist > 0.7f
                ? (roll2 < 0.7f ? K.Reeds : K.Grass, 0.5f)
                : (K.Pebbles, 0.08f);
        if (s.SpiritM < 70f && !(g is Ground.Nether or Ground.Demon))
        {
            float k = 1f - s.SpiritM / 70f;
            if (roll2 < 0.1f + 0.5f * k)
                return (roll < 0.55f ? K.SpiritHerb : roll < 0.85f ? K.Lingzhi : K.FlowersWhite, 0.55f);
        }

        // Flowers grow in single-coloured drifts, not confetti.
        float drift = Frac(s.Grove * 3.1f + s.Moist * 2.3f);
        K flower = drift < 0.36f ? K.Flowers : drift < 0.68f ? K.FlowersGold : K.FlowersWhite;
        if (s.Danger > 0.5f)
            flower = K.GrassDry;

        if (s.TownM < 60f && !wild)
            return (roll < 0.4f ? flower : K.Grass, 0.55f);

        (K kind, float d) = g switch
        {
            Ground.Grass => (roll < 0.22f ? flower
                : roll < 0.3f ? (s.Grove > 0.3f ? Either(r3, K.Fern, K.Leaves) : K.GrassDry)
                : roll < 0.34f ? K.Pebbles
                : roll < 0.4f && s.Moist < 0.25f ? K.RedEarth
                : K.Grass, 0.6f),
            Ground.Forest => (roll < 0.35f ? K.Fern
                : roll < 0.55f ? K.Leaves
                : roll < 0.8f ? K.Grass
                : roll < 0.84f && s.Moist > 0.6f ? K.Lingzhi
                : roll < 0.9f ? K.FlowersWhite
                : roll < 0.95f ? K.Pebbles
                : K.Fern, 0.65f),
            Ground.Hills => (roll < 0.45f ? K.Grass
                : roll < 0.6f ? flower
                : roll < 0.72f ? K.GrassDry
                : roll < 0.8f ? K.Fern
                : roll < 0.9f ? K.Pebbles
                : K.RedEarth, 0.5f),
            Ground.Mountain => (roll < 0.35f ? K.Pebbles
                : roll < 0.65f ? K.GrassDry
                : roll < 0.9f ? K.Grass
                : K.Fern, 0.4f * Math.Clamp(1.15f - (s.Y - 120f) / 450f, 0.1f, 1f)),
            Ground.Snow => (s.Y < 200f && roll < 0.3f ? K.GrassDry : K.Pebbles, 0.08f),
            Ground.Desert => s.WaterM < 60f ? (K.Grass, 0.4f)
                : (roll < 0.45f ? K.Pebbles : roll < 0.85f ? K.GrassDry : K.RedEarth, 0.12f),
            Ground.Ash => (roll < 0.35f ? K.Embers : roll < 0.75f ? K.Pebbles : K.GrassDry, 0.22f),
            Ground.Marsh => (roll < 0.35f ? K.Reeds
                : roll < 0.6f ? K.Grass
                : roll < 0.85f ? K.Fern
                : roll < 0.93f ? K.FlowersWhite
                : K.Leaves, 0.65f),
            Ground.Lake => (roll < 0.5f ? K.Grass
                : roll < 0.65f ? flower
                : roll < 0.8f ? K.Reeds
                : roll < 0.9f ? K.Pebbles
                : K.Fern, 0.5f),
            Ground.Jade => (roll < 0.35f ? K.Grass
                : roll < 0.65f ? K.Fern
                : roll < 0.75f ? K.FlowersWhite
                : roll < 0.85f ? K.Pebbles
                : roll < 0.9f ? K.SpiritHerb
                : roll < 0.95f ? K.Lingzhi
                : K.Leaves, 0.55f),
            Ground.Isle => (roll < 0.45f ? K.Grass
                : roll < 0.7f ? flower
                : roll < 0.85f ? K.Fern
                : roll < 0.95f ? K.Pebbles
                : K.SpiritHerb, 0.55f),
            Ground.Nether => (roll < 0.35f ? K.NetherHerb : roll < 0.7f ? K.Pebbles : K.GrassDry, 0.22f),
            Ground.Demon => (roll < 0.5f ? K.Embers : roll < 0.9f ? K.Pebbles : K.GrassDry, 0.2f),
            _ => (K.Grass, 0f),
        };
        d *= 1f - 0.6f * s.Slope;
        if (s.RoadM < 5f)
            d *= 0.5f;
        return (kind, Math.Clamp(d, 0f, 1f));
    }

    /// <summary>The old chooser (ground, roll, crest, height), kept for callers that have no <see cref="Site"/> yet.</summary>
    public static (K Kind, float Density) Pick(Ground g, float roll, float crest, float y)
    {
        var s = new Site(g, y, 0.2f, crest, 0.5f, 0f, 1e4f, 1e4f, 1e4f, 1e4f, 0f, null);
        return Tree(s, Frac(roll * 13.37f + 0.17f), Frac(roll * 7.91f + 0.53f));
    }
}
