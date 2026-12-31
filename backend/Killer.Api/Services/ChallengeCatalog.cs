namespace Killer.Api.Services;

/// <summary>Server-only secret challenge catalog. Never expose this catalog through a public endpoint.</summary>
public static class ChallengeCatalog
{
    public static IReadOnlyList<string> All { get; } =
    [
        "Faire dire « C'est pas faux » à ta cible.",
        "Faire chanter ta cible quelques secondes.",
        "Faire dire « Bonne année » à ta cible avant minuit.",
        "Faire dire trois fois le même mot.",
        "Faire faire une imitation à ta cible.",
        "Faire porter un accessoire à ta cible.",
        "Faire faire une photo amusante à ta cible.",
        "Faire raconter une blague à ta cible.",
        "Faire faire un tour sur elle-même à ta cible.",
        "Faire chanter ta cible sur une chanson choisie.",
        "Faire changer de place à ta cible.",
        "Faire raconter une histoire inventée.",
        "Faire regarder ta cible sous la table.",
        "Faire annoncer une bonne résolution à ta cible.",
        "Faire lancer un compte à rebours.",
        "Faire demander l'heure à ta cible.",
        "Faire répéter une phrase précise à ta cible.",
        "Faire fredonner une chanson à ta cible.",
        "Faire utiliser le mot « franchement » à ta cible.",
        "Faire lever les deux bras à ta cible.",
        "Faire imiter un animal à ta cible.",
        "Faire ouvrir une porte à ta cible.",
        "Faire allumer ou éteindre une lumière à ta cible.",
        "Faire s'asseoir puis se relever ta cible.",
        "Faire marcher ta cible comme un pingouin pendant 5 secondes.",
        "Faire parler ta cible avec un accent de son choix pendant une phrase.",
        "Faire donner un prénom à un objet par ta cible.",
        "Faire faire une démonstration de danse au ralenti à ta cible.",
        "Faire parler ta cible à un objet comme s'il était vivant.",
        "Faire faire trois pas en arrière à ta cible.",
        "Faire s'excuser ta cible auprès d'une chaise.",
        "Faire chanter une phrase comme à l'opéra à ta cible."
    ];
}
