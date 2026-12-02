namespace Pendu3D.Shared;

public static class Words
{
    public static readonly IReadOnlyDictionary<string, string[]> Categories = new Dictionary<string, string[]>
    {
        ["Animaux"] = ["ELEPHANT", "PAPILLON", "GIRAFE", "CROCODILE", "KANGOUROU", "HIBOU", "DAUPHIN", "PINGOUIN", "TORTUE", "ECUREUIL", "MARMOTTE", "BOUQUETIN"],
        ["Informatique"] = ["ORDINATEUR", "CLAVIER", "SERVEUR", "RESEAU", "PROGRAMME", "ALGORITHME", "PROCESSEUR", "LOGICIEL", "PIXEL", "COMPILATEUR", "SAUVEGARDE", "PAREFEU"],
        ["Nourriture"] = ["FROMAGE", "CHOCOLAT", "CROISSANT", "RACLETTE", "BAGUETTE", "FONDUE", "SPAGHETTI", "ANANAS", "FRAMBOISE", "CONFITURE", "ROSTI", "MERINGUE"],
        ["Nature"] = ["MONTAGNE", "VOLCAN", "CASCADE", "GLACIER", "FORET", "RIVIERE", "TEMPETE", "ARCHIPEL", "DESERT", "PRAIRIE", "AVALANCHE", "ORAGE"],
        ["Musique"] = ["GUITARE", "TROMPETTE", "VIOLON", "BATTERIE", "SYMPHONIE", "MELODIE", "ACCORDEON", "SAXOPHONE", "CONCERT", "PIANO", "XYLOPHONE", "CHORALE"],
        ["Espace"] = ["GALAXIE", "PLANETE", "ASTEROIDE", "COMETE", "NEBULEUSE", "SATELLITE", "FUSEE", "ASTRONAUTE", "ECLIPSE", "CONSTELLATION", "METEORITE", "ORBITE"],
        ["Objets"] = ["HORLOGE", "PARAPLUIE", "LAMPADAIRE", "BOUSSOLE", "TELESCOPE", "ESCALIER", "BIBLIOTHEQUE", "FENETRE", "CHAUSSETTE", "ASPIRATEUR", "TROTTINETTE", "CADENAS"],
    };

    public static (string Category, string Word) Pick(Random rnd, string? avoid = null)
    {
        var cats = Categories.Keys.ToArray();
        while (true)
        {
            var cat = cats[rnd.Next(cats.Length)];
            var list = Categories[cat];
            var word = list[rnd.Next(list.Length)];
            if (word != avoid) return (cat, word);
        }
    }
}
