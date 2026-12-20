
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.U2D.Sprites;
using UnityEngine;

public static class CardSetup
{
    const string Folder = "Assets/Cards";
    const string DeckPath = "Assets/Cards/StandardDeck.asset";
    const string Todo = "TODO: write what this card does.";

    struct Def
    {
        public CardKind kind;
        public string name;
        public Def(CardKind kind, string name) { this.kind = kind; this.name = name; }
    }

    static readonly Def[] Defs =
    {
        // Strategic
        new Def(CardKind.Swap, "Swap"),
        new Def(CardKind.Draw, "Draw"),
        new Def(CardKind.Force, "Force"),
        new Def(CardKind.Nullify, "Nullify"),
        new Def(CardKind.Mulligan, "Mulligan"),
        new Def(CardKind.Curse, "Curse"),
        new Def(CardKind.NuhUh, "Nuh Uh"),
        // Restriction
        new Def(CardKind.Blindness, "Blindness"),
        new Def(CardKind.Deaf, "Deaf"),
        new Def(CardKind.Schizophrenia, "Schizophrenia"),
        new Def(CardKind.Fingerless, "Fingerless"),
        new Def(CardKind.Scissorhands, "Scissorhands"),
        new Def(CardKind.Tourettes, "Tourettes"),
    };

    [MenuItem("Paraplegic/Set Up Cards")]
    public static void SetUp()
    {
        CreateCards();
        ImportArt();
    }

    static void CreateCards()
    {
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", "Cards");

        var cards = new List<CardData>();
        int created = 0;
        foreach (var d in Defs)
        {
            string path = Folder + "/" + d.name.Replace(" ", "") + ".asset";
            var card = AssetDatabase.LoadAssetAtPath<CardData>(path);
            if (card == null)
            {
                card = ScriptableObject.CreateInstance<CardData>();
                card.EditorInit(d.kind, d.name, Todo);
                AssetDatabase.CreateAsset(card, path);
                created++;
            }
            cards.Add(card);
        }

        var deck = AssetDatabase.LoadAssetAtPath<DeckList>(DeckPath);
        if (deck == null)
        {
            deck = ScriptableObject.CreateInstance<DeckList>();
            AssetDatabase.CreateAsset(deck, DeckPath);
        }
        deck.EditorSet(cards);
        EditorUtility.SetDirty(deck);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("Card setup: " + created + " new card assets, " + cards.Count + " in StandardDeck (" + deck.TotalCards + " cards total).");
    }


    static void ImportArt()
    {
        var cardsByName = new Dictionary<string, CardData>();
        foreach (var guid in AssetDatabase.FindAssets("t:CardData"))
        {
            var card = AssetDatabase.LoadAssetAtPath<CardData>(AssetDatabase.GUIDToAssetPath(guid));
            if (card != null) cardsByName[card.name.ToLowerInvariant()] = card;
        }
        var deck = AssetDatabase.LoadAssetAtPath<DeckList>(DeckPath);

        var done = new List<string>();
        var problems = new List<string>();
        var skipped = new List<string>();
        var cardsWithArt = new HashSet<string>();

        foreach (var guid in AssetDatabase.FindAssets("-Sheet t:Texture2D", new[] { "Assets" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            string key = Path.GetFileNameWithoutExtension(path).Replace("-Sheet", "").Trim();
            string lower = key.ToLowerInvariant();

            bool isBack = lower.Contains("back");
            CardData card = null;
            if (!isBack && !cardsByName.TryGetValue(lower, out card))
            {
                // Not a card sheet (for example a lobby screen). Leave it completely alone.
                skipped.Add(Path.GetFileName(path));
                continue;
            }
            if (isBack && deck == null)
            {
                problems.Add(Path.GetFileName(path) + ": " + DeckPath + " not found");
                continue;
            }

            int frames = CountFrames(path, out string error);
            if (frames <= 0) { problems.Add(Path.GetFileName(path) + ": " + error); continue; }

            Slice(path, key, frames);
            var sprites = AssetDatabase.LoadAllAssetRepresentationsAtPath(path)
                .OfType<Sprite>().OrderBy(s => s.rect.x).ToArray();
            if (sprites.Length != frames)
            {
                problems.Add(Path.GetFileName(path) + ": expected " + frames + " frames but got " + sprites.Length);
                continue;
            }

            if (isBack) SetSprites(deck, "cardBackFrames", sprites);
            else { SetSprites(card, "faceFrames", sprites); cardsWithArt.Add(lower); }
            done.Add(key + " (" + frames + " frames)");
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log("Card art imported: " + (done.Count == 0 ? "nothing" : string.Join(", ", done)));
        foreach (var p in problems) Debug.LogWarning("Card setup: " + p);
        if (skipped.Count > 0)
            Debug.Log("Card setup: ignored sheets that are not cards: " + string.Join(", ", skipped));

        var stillPlain = cardsByName.Where(kv => !cardsWithArt.Contains(kv.Key) && !kv.Value.HasFaceArt)
                                    .Select(kv => kv.Value.name).ToList();
        if (stillPlain.Count > 0)
            Debug.Log("Cards with no art yet (they show a plain placeholder): " + string.Join(", ", stillPlain));
    }

    static int CountFrames(string assetPath, out string error)
    {
        error = null;
        string full = Path.GetFullPath(assetPath);
        byte[] header = new byte[24];
        using (var fs = File.OpenRead(full))
        {
            if (fs.Read(header, 0, 24) < 24) { error = "not a PNG"; return 0; }
        }
        int width = (header[16] << 24) | (header[17] << 16) | (header[18] << 8) | header[19];
        int height = (header[20] << 24) | (header[21] << 16) | (header[22] << 8) | header[23];
        if (height != CardLayout.ArtHeight)
        {
            error = "height is " + height + " but cards are " + CardLayout.ArtHeight + " tall";
            return 0;
        }
        if (width % CardLayout.ArtWidth != 0)
        {
            error = "width " + width + " is not a multiple of " + CardLayout.ArtWidth;
            return 0;
        }
        return width / CardLayout.ArtWidth;
    }

    static void Slice(string path, string key, int frames)
    {
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Multiple;
        importer.maxTextureSize = 2048;
        importer.mipmapEnabled = false;
        importer.alphaIsTransparency = true;
        importer.textureCompression = TextureImporterCompression.CompressedHQ;
        importer.SaveAndReimport();

        var factory = new SpriteDataProviderFactories();
        factory.Init();
        var provider = factory.GetSpriteEditorDataProviderFromObject(importer);
        provider.InitSpriteEditorDataProvider();

        var rects = new SpriteRect[frames];
        for (int i = 0; i < frames; i++)
        {
            rects[i] = new SpriteRect
            {
                name = key + "_" + i,
                rect = new Rect(i * CardLayout.ArtWidth, 0, CardLayout.ArtWidth, CardLayout.ArtHeight),
                alignment = SpriteAlignment.Center,
                pivot = new Vector2(0.5f, 0.5f),
                spriteID = UnityEditor.GUID.Generate(),
            };
        }
        provider.SetSpriteRects(rects);

        var idProvider = provider.GetDataProvider<ISpriteNameFileIdDataProvider>();
        idProvider.SetNameFileIdPairs(rects.Select(r => new SpriteNameFileIdPair(r.name, r.spriteID)).ToList());

        provider.Apply();
        ((AssetImporter)provider.targetObject).SaveAndReimport();
    }

    static void SetSprites(Object target, string field, Sprite[] sprites)
    {
        var so = new SerializedObject(target);
        var prop = so.FindProperty(field);
        prop.arraySize = sprites.Length;
        for (int i = 0; i < sprites.Length; i++)
            prop.GetArrayElementAtIndex(i).objectReferenceValue = sprites[i];
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(target);
    }
}