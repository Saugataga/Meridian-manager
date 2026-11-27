namespace HeavenDefier.Features;

/// <summary>One event on the Fate page.</summary>
/// <param name="Id">The game's event id, as it appears in EventCatalog.MaybeTrigger's list.</param>
/// <param name="Name">The game's own title for it.</param>
/// <param name="Description">What it is, when it can come, and how rare it is.</param>
/// <param name="Now">Whether "Happen now" may start it (the game's own lists say when it can).</param>
internal sealed record FateEvent(string Id, string Name, string Description, bool Now);

/// <summary>
/// The rare events the Fate page controls, with the game's titles and conditions
/// (EventCatalog.MaybeTrigger, SocietyEvents.Options, WorldStage.Options, Encounters.Options).
/// "Roughly once in N years" = the game's weight against a typical month's list, counting only
/// years spent where the event can come; travelling makes everything about twice as frequent.
/// </summary>
internal static class FateEvents
{
    public static readonly (string Title, FateEvent[] Events)[] Groups =
    {
        ("Fortunes", new FateEvent[]
        {
            new(FateFeature.Ring, "A Voice in the Ring",
                "In a pile of junk, an old black ring with an immortal's remnant soul in it. Accept the old master and he teaches you a method and an attack art, and +5 comprehension; now and then he tries to devour your soul instead. Anywhere, any realm, once a life. Roughly once in 600 years (more with luck and a Fortune core).", true),
            new("cave", "Hidden Cave",
                "A cave mouth behind the vines: an inheritance, treasure and a manual, a restriction, or a beast's lair. In the wilds and on the road. Roughly once in 20 to 40 years there.", true),
            new("map_fragment", "A Torn Map",
                "A fragment of an ancient map, marked with a vanished sect's seal: follow it and a quest begins. In the wilds or a settlement, while no map quest is open. Roughly once in 70 years.", false),
            new("hidden_master", "A Hermit in the Wilds",
                "A hidden master in a hut no map records, who may teach you. Only where such a master lives, once for each master. Comes within about ten years of staying there.", true),
            new("more:sword", "The Talking Sword",
                "A weapon on a second-hand rack calls out to you: buy it and a weapon spirit is already awake in it. In a city or town, with 100 spirit stones, once a life. Roughly once in 200 years.", true),
            new("more:tomb", "The Wrong Tomb",
                "What looked like an inheritance is a senior's seclusion, two realms above you, and they have just woken. In the wilds, outside secret realms. Roughly once in 250 years.", true),
            new("more:star", "A Falling Star",
                "A star comes down beyond the ridge: race the others for its star-metal, or watch the sky it fell from for insight. In the wilds. Roughly once in 200 years.", true),
            new("more:glimpse", "A Glimpse of an Immortal",
                "A True or Golden Immortal passes overhead with their dao unhidden: gaze for deep insight, at a cost to the weak. In the wilds of the lower realm, up to Deity Transformation. Roughly once in 1,000 years.", true),
            new("more:fake_senior", "A Hidden Expert",
                "A shabby stranger sells a 'supreme manual'. Most are frauds; one in four is real. In a settlement, with 300 spirit stones. Roughly once in 100 years.", true),
            new("more:debt", "A Debt of a Past Life",
                "Someone knows your soul from a past life: a debt to repay, or a death to answer for. Only after a past life or with a lineage. Roughly once in 250 years.", true),
        }),
        ("Bonds", new FateEvent[]
        {
            new("more:betrothal", "The Betrothal",
                "A clan's elders bring a contract your parents sealed: honour it, buy your way out, or set a duel in three years. Unwed, 16 to 60, both parents gone, and a clan cultivator within a realm of you unwed. Once a life. Roughly once in 130 years.", true),
            new("proposal", "A Proposal",
                "Someone who loves you asks to walk the path as dao companions. Only when someone already feels that way. Roughly once in 40 years.", false),
            new("more:covetous", "A Covetous Elder",
                "A ruthless elder two realms above you wants you as their dao companion, willing or not. Charm 70 or more, in a settlement. Roughly once in 1,000 years.", true),
            new("heirloom", "The Stolen Heirloom",
                "A parent comes to you: the family heirloom was stolen. A quest. While a parent lives. Roughly once in 170 years.", false),
            new("more:letter", "A Dying Request",
                "Someone you killed pressed a letter on you for their kin. Within six months of such a kill; about one kill in fifty brings it.", true),
            new("disciple_seeker", "A Youth Kneels",
                "A ragged youth begs to be your disciple. Foundation Building or above, with fewer than three disciples. Roughly once in 70 years.", false),
        }),
        ("Trouble", new FateEvent[]
        {
            new("more:auction_rival", "The Auction Rival",
                "A young master outbids you out of spite. In a city, with 200 spirit stones. Roughly once in 80 years.", true),
            new("more:young_master", "The Arrogant Young Master",
                "A sect's arrogant heir blocks your path. In a settlement near their sect, at most once a year. Roughly once in 330 years.", true),
            new("more:imposter", "A Face Like Yours",
                "Someone has been wearing your face in town. Fame 100 or more, in a settlement. Roughly once in 650 years.", true),
            new("more:tribulation", "The Tribulation Next Door",
                "A stranger's tribulation is about to fall where you stand: watch it for insight, or strike. Foundation Building or above. Roughly once in 330 years.", true),
            new("more:furnace", "The Bursting Furnace",
                "An alchemist's furnace is about to burst in the market. In a settlement. Roughly once in 100 years.", true),
            new("more:cub", "The Wounded Cub",
                "A wounded cub of a great beast follows you. In the wilds. Roughly once in 200 years.", true),
            new("more:petition", "A Mortal's Petition",
                "A village begs you to deal with what is taking their children. In a mortal town, Foundation Building or above. Roughly once in 65 years.", true),
            new("more:hunt_call", "A Call to Hunt",
                "The sects call a hunt for someone of the opposite karma. In a settlement, Foundation Building or above. Roughly once in 400 years.", true),
            new("more:righteous_hunt", "The Righteous Hunt",
                "Righteous cultivators come for the blood on your hands. Karma -700 or lower. Roughly once in 40 to 100 years.", true),
            new("more:heavenly_envoy", "An Envoy of Heaven",
                "Heaven sends an envoy a realm above you to weigh your debts. Karma -700 or lower. Roughly once in 400 to 1,000 years.", true),
            new("more:assassins", "Knives in the Dark",
                "A demonic sect's knife comes for a saint. Karma 700 or higher. Roughly once in 40 to 100 years.", true),
            new("more:nether_fiend", "A Fiend from Below",
                "Something from the depths comes for your merit. Karma 700 or higher. Roughly once in 400 to 1,000 years.", true),
            new("demonic_offer", "A Dark Invitation",
                "A demonic sect elder invites you to join. In a settlement, with infamy over 30, or sectless at Foundation Building. Roughly once in 50 years.", false),
        }),
        ("Sect", new FateEvent[]
        {
            new("sect_intrigue", "Whispers in the Halls",
                "Two elders court the disciples for the succession. Inner disciple or above, without a patron. Roughly once in 100 years.", true),
            new("elder_defects", "Betrayal",
                "An elder empties a fifth of the treasury and flees past you. Not the leader, sect treasury over 500. Roughly once in 250 years.", true),
            new("usurper", "A Challenge for the Seat",
                "An ambitious elder challenges you for the leadership. Sect leader, approval under 60. Roughly once in 170 years.", true),
        }),
    };

    public static readonly Dictionary<string, FateEvent> ById =
        Groups.SelectMany(g => g.Events).ToDictionary(e => e.Id);
}
