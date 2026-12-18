using System;

// NFR-19: Celé číslo chránené proti úprave v pamäti (napr. Cheat Engine, GameGuardian).
//
// Hodnota sa v pamäti nikdy nenachádza priamo - sú v nej dve kópie zakódované rôznymi náhodnými maskami.
// Hľadanie "1130 mincí" v pamäti preto nič nenájde. Ak niekto jednu kópiu prepíše, kópie sa prestanú
// zhodovať: TryGet vráti false a menšiu z hodnôt (podvádzanie takmer vždy hodnotu zvyšuje).
// Pri každom zápise sa masky menia, takže ani porovnávanie pamäte medzi dvoma stavmi nepomôže.
[Serializable]
public struct ProtectedInt
{
    int a, maskA;
    int b, maskB;
    bool initialized;

    static readonly Random rng = new Random();

    public ProtectedInt(int value) : this()
    {
        Set(value);
    }

    public bool IsInitialized => initialized;

    public void Set(int value)
    {
        maskA = rng.Next(int.MinValue, int.MaxValue);
        maskB = rng.Next(int.MinValue, int.MaxValue) | 1;
        a = value ^ maskA;
        b = unchecked(value * 7 + 13) ^ maskB;   // druhá kópia uložená v inom tvare
        initialized = true;
    }

    // true = hodnota je v poriadku. false = pamäť bola zmenená zvonka (value = bezpečnejšia, menšia hodnota).
    public bool TryGet(out int value)
    {
        int fromA = a ^ maskA;
        int fromB = Decode(b ^ maskB);

        if (fromA == fromB)
        {
            value = fromA;
            return true;
        }

        value = Math.Min(fromA, fromB);
        return false;
    }

    // Inverzia k value * 7 + 13 (7 je nepárne -> má inverzný prvok modulo 2^32).
    static int Decode(int encoded)
    {
        const int InverseOf7 = -1227133513;   // 7 * InverseOf7 = 1 (mod 2^32)
        return unchecked((encoded - 13) * InverseOf7);
    }
}
