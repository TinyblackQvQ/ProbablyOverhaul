namespace ProbablyOverhaul.Story.Content;

// These REV13 lines ship with English defaults for language tables missing the key.
internal static class Rev13DialogueDefaults
{
    internal static string For(string key) => key switch
    {
        "dialog_eleanor_bail_1" => "Shopkeeper. A word about the girl we picked up here, Eleanor.",
        "dialog_eleanor_bail_2" => "She swears someone set her up. She says you might be willing to post her bail.",
        "dialog_eleanor_bail_3" => "Bail is set at {0} Credits.",
        "dialog_eleanor_bail_choice_pay" => "[Pay her bail ({0} Credits)]",
        "dialog_eleanor_bail_choice_vouch" => "[Vouch for her ({0} Security rep+)]",
        "dialog_eleanor_bail_declined" => "Suit yourself. She stays where she is.",
        "dialog_eleanor_bail_paid" => "Paid in full. She'll be out by tomorrow.",
        "dialog_eleanor_bail_vouched" => "Ok, you've done a few favors for us. We will let this slide.",
        "dialog_eleanor_freed_1" => "Security let me go. They said it was thanks to you.",
        "dialog_eleanor_freed_2" => "That crate wasn't mine and I don't have an uncle.",
        "dialog_eleanor_freed_3" => "Someone wanted me behind bars, just like my mother.",
        "dialog_eleanor_freed_4" => "I won't forget this. Thank you.",
        "dialog_georgio_serpico_food_accept_1" => "Excellent! The young man will eat like a king tonight.",
        "dialog_georgio_serpico_food_accept_2" => "A friend of yours is a friend of Georgio!",
        "dialog_georgio_serpico_food_decline" => "No problem, my friend. Georgio trusts you to feed him yourself.",
        "dialog_georgio_serpico_food_favor_1" => "For a friend of the Lower Levels? Say no more.",
        "dialog_georgio_serpico_food_favor_choice" => "[Call in a favor ({0} Lower Levels rep+)]",
        "dialog_georgio_serpico_food_offer_1" => "The young man is very hungry, yes? Georgio happens to have a crate of Nutrifruits.",
        "dialog_georgio_serpico_food_offer_2" => "For {0} Credits, Georgio drops them off for you. You do not have to bring a single bite!",
        "dialog_georgio_serpico_food_unable_1" => "Hmm... but Georgio hears you cannot go to the Dumping Ground these days.",
        "dialog_georgio_serpico_food_unable_2" => "No worries! Georgio happens to have a crate of Nutrifruits.",
        "dialog_georgio_serpico_food_unable_3" => "For {0} Credits, Georgio drops them off for you. Otherwise, Georgio fears the young man will not make it.",
        "dialog_georgio_serpico_food_unable_decline" => "Georgio understands. Let us hope the young man finds food on his own.",
        _ => null
    };
}
