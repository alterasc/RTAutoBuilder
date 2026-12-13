using Kingmaker.Blueprints;
using Kingmaker.UnitLogic.Levelup.Selections;
using Kingmaker.UnitLogic.Levelup.Selections.Feature;
using Kingmaker.UnitLogic.Progression.Paths;
using System.Numerics;

namespace RTAutoBuilder;

internal static class BuildCodeDecoder
{
    public const string ExemplarArchetype = "bcefe9c41c7841c9a99b1dbac1793025";

    public const int CurrentBuildPlanVersion = 2;
    public static class Base62
    {
        private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";

        internal static byte[] DecodeWithLength(string input)
        {
            BigInteger value = BigInteger.Zero;

            foreach (char c in input)
            {
                int index = Alphabet.IndexOf(c);
                if (index < 0)
                    throw new ArgumentException("Invalid Base62 character");

                value = value * 62 + index;
            }

            var bytes = new List<byte>();
            while (value > 0)
            {
                bytes.Insert(0, (byte)(value & 0xFF));
                value >>= 8;
            }

            if (bytes.Count == 0)
                return [];

            int length = bytes[0];
            if (length < 0 || length > bytes.Count - 1)
                throw new ArgumentException("Invalid length prefix");

            return bytes.GetRange(1, length).ToArray();
        }

        public static string EncodeWithLength(byte[] data)
        {
            if (data == null)
                throw new ArgumentNullException(nameof(data));
            if (data.Length > 255)
                throw new ArgumentException("Data too long to encode with single-byte length prefix");

            var withLength = new byte[data.Length + 1];
            withLength[0] = (byte)data.Length;
            Array.Copy(data, 0, withLength, 1, data.Length);

            BigInteger value = BigInteger.Zero;
            foreach (byte b in withLength)
            {
                value = (value << 8) | b;
            }

            if (value == BigInteger.Zero)
                return Alphabet[0].ToString();

            var chars = new List<char>();
            while (value > 0)
            {
                value = BigInteger.DivRem(value, 62, out BigInteger rem);
                chars.Add(Alphabet[(int)rem]);
            }

            chars.Reverse();
            return new string(chars.ToArray());
        }
    }

    internal static BuildPlan Decode(string code)
    {
        if (string.IsNullOrEmpty(code))
        {
            throw new Exception("Empty code");
        }
        byte[] arr;
        try
        {
            arr = Base62.DecodeWithLength(code);
        }
        catch (Exception e)
        {
            throw new Exception("Base62 decode error", e);
        }
        var unpacker = new BitUnpacker(arr);
        var result = new BuildPlan();
        result.BuildCode = code;
        result.Version = unpacker.Read(5);
        if (result.Version < 1)
        {
            throw new Exception($"Invalid code version: {result.Version}");
        }
        if (result.Version > 3)
        {
            throw new Exception($"Build is marked for version ({result.Version}) not supported by this mod version. Update the mod.");
        }
        CharacterEnum character;

        int index = unpacker.Read(5);
        if (Enum.IsDefined(typeof(CharacterEnum), index))
        {
            character = (CharacterEnum)index;
        }
        else
        {
            throw new Exception($"Code for unknown character, index {index}");
        }

        result.UnitId = character.ToString();
        BlueprintCareerPath firstArchetype;
        BlueprintCareerPath? secondArchetype = null;
        try
        {
            if (result.Version < 3)
            {
                result.FirstArchetype = unpacker.ReadGroup(FeatureGroup.ChargenCareerPath, 4);
                result.SecondArchetype = unpacker.ReadGroup(FeatureGroup.ChargenCareerPath, 4);
            }
            else
            {
                result.FirstArchetype = unpacker.ReadGroup(FeatureGroup.ChargenCareerPath);
                result.SecondArchetype = unpacker.ReadGroup(FeatureGroup.ChargenCareerPath);
            }
            firstArchetype = ResourcesLibrary.TryGetBlueprint<BlueprintCareerPath>(result.FirstArchetype);
            if (!string.IsNullOrEmpty(result.SecondArchetype))
            {
                secondArchetype = ResourcesLibrary.TryGetBlueprint<BlueprintCareerPath>(result.SecondArchetype);
            }
        }
        catch (Exception e)
        {
            throw new Exception($"Plan must have at least first archetype set: {e.Message}");
        }
        if (firstArchetype == null)
        {
            throw new Exception($"Plan must have at least first archetype set");
        }
        foreach (var stat in PlayerStatsSorted)
        {
            result.Attributes[stat] = unpacker.Read(2);
        }
        result.Homeworld = unpacker.ReadGroup(FeatureGroup.ChargenHomeworld);

        result.ChargenSelections[nameof(FeatureGroup.ChargenImperialWorld)] = unpacker.ReadGroup(FeatureGroup.ChargenImperialWorld);

        if (result.Version == 1)
        {
            // ForgeWorld was 1 bit shorter
            result.ChargenSelections[nameof(FeatureGroup.ChargenForgeWorld)] = unpacker.ReadGroup(FeatureGroup.ChargenForgeWorld, 2);
            result.Origin = unpacker.ReadGroup(FeatureGroup.ChargenOccupation, 5);
        }
        else
        {
            result.ChargenSelections[nameof(FeatureGroup.ChargenForgeWorld)] = unpacker.ReadGroup(FeatureGroup.ChargenForgeWorld);
            result.Origin = unpacker.ReadGroup(FeatureGroup.ChargenOccupation);
        }
        result.ChargenSelections[nameof(FeatureGroup.ChargenNavigator)] = unpacker.ReadGroup(FeatureGroup.ChargenNavigator);
        result.ChargenSelections[nameof(FeatureGroup.ChargenPsyker)] = unpacker.ReadGroup(FeatureGroup.ChargenPsyker);
        result.ChargenSelections[nameof(FeatureGroup.ChargenArbitrator)] = unpacker.ReadGroup(FeatureGroup.ChargenArbitrator);
        result.ChargenSelections[nameof(FeatureGroup.ChargenMomentOfTriumph)] = unpacker.ReadGroup(FeatureGroup.ChargenMomentOfTriumph);
        result.ChargenSelections[nameof(FeatureGroup.ChargenDarkestHour)] = unpacker.ReadGroup(FeatureGroup.ChargenDarkestHour);

        var exemplarArchetype = ResourcesLibrary.TryGetBlueprint<BlueprintCareerPath>(ExemplarArchetype);
        ReadArchetypeSelections(result, unpacker, firstArchetype);
        if (secondArchetype != null)
        {
            ReadArchetypeSelections(result, unpacker, secondArchetype);
            ReadArchetypeSelections(result, unpacker, exemplarArchetype);
        }
        return result;
    }

    internal static string ReencodeAsCharacter(string originalCode, CharacterEnum newCharacter)
    {
        var bytes = Base62.DecodeWithLength(originalCode);
        var unpacker = new BitUnpacker(bytes);

        int version = unpacker.Read(5);
        int _ = unpacker.Read(5);

        List<int> choices = [version, (int)newCharacter];
        List<int> bitsPerChoice = [5, 5];

        while (unpacker.HasMore())
        {
            choices.Add(unpacker.Read(1));
            bitsPerChoice.Add(1);
        }

        byte[] packed = BitPacker.PackChoices([.. choices], [.. bitsPerChoice]);
        return Base62.EncodeWithLength(packed);
    }

    private static void ReadArchetypeSelections(BuildPlan result, BitUnpacker unpacker, BlueprintCareerPath archetype)
    {
        result.Selections[archetype.AssetGuid] = [];
        for (int i = 0; i < archetype.RankEntries.Length; i++)
        {
            BlueprintPath.RankEntry entry = archetype.RankEntries[i];
            var rank = i + 1;
            if (entry.m_Selections.Length > 0)
            {
                for (int j = 0; j < entry.m_Selections.Length; j++)
                {
                    var featureSelection = entry.m_Selections[j].Get() as BlueprintSelectionFeature;
                    try
                    {
                        var sel = unpacker.ReadGroup(featureSelection!.Group);
                        result.Selections[archetype.AssetGuid].Add(new BuildPlan.PlanRankEntry
                        {
                            FeatureGroup = featureSelection.Group.ToString(),
                            Rank = rank,
                            Selection = sel
                        });
                    }
                    catch (Exception e)
                    {
                        throw new Exception($"Error when decoding selection for archetype {archetype} at rank {rank}, group: {featureSelection?.Group}", e);
                    }
                }
            }
        }
    }

    public static string[] PlayerStatsSorted = [
        "WarhammerWeaponSkill",
        "WarhammerBallisticSkill",
        "WarhammerStrength",
        "WarhammerToughness",
        "WarhammerAgility",
        "WarhammerIntelligence",
        "WarhammerPerception",
        "WarhammerWillpower",
        "WarhammerFellowship"
    ];

    public static int GetGroupLength(FeatureGroup group)
    {
        return GetGroupLength(MapGroup(group));
    }

    public static int GetGroupLength(string group)
    {
        var groupLength = Main.CodeGuidMap[group].Count;
        var bitsNeeded = (int)Math.Ceiling(Math.Log(groupLength + 1, 2));
        return bitsNeeded;
    }

    public static string MapGroup(FeatureGroup group)
    {
        return group switch
        {
            FeatureGroup.ActiveAbility or FeatureGroup.FirstCareerAbility or FeatureGroup.SecondCareerAbility or FeatureGroup.FirstOrSecondCareerAbility => "Ability",
            FeatureGroup.Talent or FeatureGroup.FirstCareerTalent or FeatureGroup.SecondCareerTalent or FeatureGroup.FirstOrSecondCareerTalent or FeatureGroup.CommonTalent => "Talent",
            FeatureGroup.ChargenCareerPath => "CareerPath",
            FeatureGroup.None => string.Empty,
            _ => group.ToString(),
        };
    }

    private class BitUnpacker
    {
        private readonly byte[] _data;
        private int _bitOffset;

        public BitUnpacker(byte[] data)
        {
            _data = data ?? throw new ArgumentNullException(nameof(data));
            _bitOffset = 0;
        }

        public int Read(int bits)
        {
            int value = 0;

            for (int i = 0; i < bits; i++)
            {
                int byteIndex = _bitOffset >> 3;
                int bitIndex = 7 - (_bitOffset & 7);

                int bit = (_data[byteIndex] >> bitIndex) & 1;

                value = (value << 1) | bit;
                _bitOffset++;
            }
            return value;
        }

        public string ReadGroup(FeatureGroup featureGroup, int length = 0)
        {
            string mappedGroup = MapGroup(featureGroup);
            if (length == 0)
            {
                length = GetGroupLength(mappedGroup);
            }

            int value = Read(length);
            if (value == 0)
            {
                return string.Empty;
            }
            Main.Log.Log($"Read {value}, bits {length}, group {featureGroup}");
            try
            {
                var result = Main.CodeGuidMap[mappedGroup][value];
                Main.Log.Log($"Decoded {value}, bits {length}, group {featureGroup} into {result}");
                return result;
            }
            catch (Exception e)
            {
                throw new Exception($"Could not decode {value}, bits {length}, group {featureGroup}", e);
            }
        }

        public bool HasMore()
        {
            return _bitOffset < _data.Length * 8;
        }
    }
}



public static class BitPacker
{
    public static byte[] PackChoices(int[] choices, int[] bitsPerChoice)
    {
        if (choices == null)
            throw new ArgumentNullException(nameof(choices));
        if (bitsPerChoice == null)
            throw new ArgumentNullException(nameof(bitsPerChoice));
        if (choices.Length != bitsPerChoice.Length)
            throw new ArgumentException($"choices and bitsPerChoice must have the same length {choices.Length} {bitsPerChoice.Length}");

        int bitLength = 0;
        for (int i = 0; i < bitsPerChoice.Length; i++)
            bitLength += bitsPerChoice[i];

        int byteLength = (bitLength + 7) / 8;
        var buffer = new byte[byteLength];

        int bitOffset = 0;

        for (int i = 0; i < choices.Length; i++)
        {
            int value = choices[i];
            int bits = bitsPerChoice[i];

            for (int b = bits - 1; b >= 0; b--)
            {
                int bit = (value >> b) & 1;

                int byteIndex = bitOffset >> 3;
                int bitIndex = 7 - (bitOffset & 7);

                if (bit == 1)
                    buffer[byteIndex] |= (byte)(1 << bitIndex);

                bitOffset++;
            }
        }

        return buffer;
    }
}