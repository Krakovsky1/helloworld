using System;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

// NFR-19: Podpis uloženej hry (HMAC-SHA256).
//
// Pri uložení sa z obsahu súboru vypočíta podpis a zapíše sa do poľa "signature". Pri načítaní sa podpis
// vypočíta znova - ak niekto v save.json zmení čo i len jednu hodnotu (mince, energiu, hodnotu rezortu,
// úrovne budov...), podpis nesedí a súbor sa odmietne (SaveManager potom skúsi zálohu save.json.bak).
//
// Podpisuje sa presný text súboru (nie znova uložené dáta), takže novšia verzia hry s ďalšími poľami
// stále overí staršie podpísané súbory (NFR-17).
//
// Staré uložené hry bez podpisu (pred NFR-19) sa načítajú normálne a pri ďalšom uložení sa podpíšu.
// Keď už zariadenie raz uložilo podpísanú hru, súbor bez podpisu sa považuje za upravený
// (niekto podpis zmazal, aby obišiel kontrolu).
//
// Obmedzenie: kľúč je v hre, takže skúsený útočník s dekompilátorom ho vie nájsť. Úplnú ochranu
// by dalo len overovanie na serveri - hra zatiaľ server nemá (ServerClock používa len čas).
public static class SaveIntegrity
{
    public const string SignatureField = "signature";
    public const string SignedFlagKey = "nfr19_save_signed";

    static readonly Regex SignaturePattern =
        new Regex("\"" + SignatureField + "\"\\s*:\\s*\"([0-9a-fA-F]*)\"", RegexOptions.Compiled);

    // Kľúč poskladaný z častí, aby nebol v súbore hry ako jeden čitateľný reťazec.
    static byte[] key;
    static byte[] Key
    {
        get
        {
            if (key != null) return key;
            var parts = new[] { "Tr0p1c", "@l-R3s", "0rt#NFR", "19!" };
            key = SHA256.Create().ComputeHash(Encoding.UTF8.GetBytes(string.Join("|", parts)));
            return key;
        }
    }

    public enum Result
    {
        Valid,          // podpis sedí
        Unsigned,       // starý súbor bez podpisu - prijatý (podpíše sa pri ďalšom uložení)
        Tampered        // podpis nesedí alebo bol zmazaný
    }

    // json = text, v ktorom je "signature": "" (prázdny). Vráti ten istý text s doplneným podpisom.
    public static string Sign(string json)
    {
        if (!SignaturePattern.IsMatch(json))
            throw new InvalidOperationException("Uložená hra nemá pole \"" + SignatureField + "\".");

        string unsigned = SetSignature(json, "");
        string signature = Compute(unsigned);

        MarkSigned();
        return SetSignature(unsigned, signature);
    }

    public static Result Verify(string json, out string reason)
    {
        var match = SignaturePattern.Match(json);
        string signature = match.Success ? match.Groups[1].Value : "";

        if (string.IsNullOrEmpty(signature))
        {
            if (HasSignedBefore)
            {
                reason = "chýba podpis, hoci toto zariadenie už ukladalo podpísané hry";
                return Result.Tampered;
            }
            reason = "starší súbor bez podpisu";
            return Result.Unsigned;
        }

        string expected = Compute(SetSignature(json, ""));
        if (!FixedTimeEquals(expected, signature.ToLowerInvariant()))
        {
            reason = "podpis nesedí - súbor bol upravený mimo hry";
            return Result.Tampered;
        }

        reason = "";
        return Result.Valid;
    }

    public static bool HasSignedBefore => PlayerPrefs.GetInt(SignedFlagKey, 0) == 1;

    static void MarkSigned()
    {
        if (HasSignedBefore) return;
        PlayerPrefs.SetInt(SignedFlagKey, 1);
        PlayerPrefs.Save();
    }

    // Pre testovacie nástroje v editore (načítanie starej vzorky bez podpisu = ako po aktualizácii hry).
    public static void ForgetSignedFlag()
    {
        PlayerPrefs.DeleteKey(SignedFlagKey);
        PlayerPrefs.Save();
    }

    static string SetSignature(string json, string signature)
    {
        return SignaturePattern.Replace(json, "\"" + SignatureField + "\": \"" + signature + "\"", 1);
    }

    static string Compute(string text)
    {
        // Konce riadkov sa zjednotia, aby podpis nezávisel od toho, či súbor prešiel cez Windows / git.
        string normalized = text.Replace("\r\n", "\n");
        using (var hmac = new HMACSHA256(Key))
        {
            byte[] hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(normalized));
            var sb = new StringBuilder(hash.Length * 2);
            foreach (byte x in hash) sb.Append(x.ToString("x2"));
            return sb.ToString();
        }
    }

    static bool FixedTimeEquals(string x, string y)
    {
        if (x.Length != y.Length) return false;
        int diff = 0;
        for (int i = 0; i < x.Length; i++) diff |= x[i] ^ y[i];
        return diff == 0;
    }
}
