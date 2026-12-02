using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public class TerrainMaterialProfile
{
    [Header("Метаданные")]
    public string name = "Новый материал";
    [TextArea] public string description = "";

    [Header("Визуал (TerrainLayer)")]
    public Texture2D diffuseTexture;
    public Texture2D normalMapTexture;
    public Vector2 tileSize = new Vector2(15, 15);
    public Vector2 tileOffset = Vector2.zero;
    [Range(0f, 1f)] public float smoothness = 0.2f;
    [Range(0f, 1f)] public float metallic = 0f;
    public Color specular = new Color(0.2f, 0.2f, 0.2f);
    [Range(0f, 2f)] public float normalScale = 1f;

    [Header("Геометрия (шум деформации)")]
    public NoiseType noiseType = NoiseType.Perlin;
    [Tooltip("Высота неровностей в метрах")] public float amplitude = 0.1f;
    [Tooltip("Сдвиг всей поверхности вверх/вниз в метрах. Камень насыпает, низина срезает.")]
    public float heightBias = 0f;
    [Tooltip("Частота шума, 1/м")] public float frequency = 0.1f;
    [Tooltip("Растяжение шума по X и Z. Для барханов — вытянуть вдоль гребня")]
    public Vector2 noiseScale = new Vector2(1f, 1f);
    public int seed = 1;
    [Range(1, 8)] public int octaves = 4;
    public float lacunarity = 2f;
    public float gain = 0.5f;
    [Tooltip("Резкость пиков для Ridged/Terrace")] public float sharpness = 1f;
    [Tooltip("Число плоских уровней для Terrace (уступы камня)")] public int terraceSteps = 4;

    public TerrainMaterialProfile Clone() => (TerrainMaterialProfile)MemberwiseClone();

    public void ApplyToLayer(TerrainLayer layer)
    {
        if (layer == null) return;
        layer.name = name;
        if (diffuseTexture) layer.diffuseTexture = diffuseTexture;
        if (normalMapTexture) layer.normalMapTexture = normalMapTexture;
        layer.tileOffset = tileOffset;
        layer.smoothness = smoothness;
        layer.metallic = metallic;
        layer.specular = specular;
        layer.normalScale = normalScale;
    }
}

[System.Serializable]
public class MaterialProfileLibrary
{
    public List<TerrainMaterialProfile> profiles = new();
    public TerrainMaterialProfile Get(int index) =>
        (index >= 0 && index < profiles.Count) ? profiles[index] : null;

    public void ApplyAllToTerrain(Terrain terrain)
    {
        if (terrain == null) return;
        TerrainLayer[] layers = terrain.terrainData.terrainLayers;
        int count = Mathf.Min(layers.Length, profiles.Count);
        for (int i = 0; i < count; i++) profiles[i].ApplyToLayer(layers[i]);
    }

    public static MaterialProfileLibrary CreateDefault()
    {
        var lib = new MaterialProfileLibrary();
        // Порядок = порядку слоёв Terrain: 0 Трава, 1 Земля, 2 Камень, 3 Песок
        lib.profiles.Add(new TerrainMaterialProfile
        {
            name = "Трава",
            description = "Лёгкая рябь.",
            noiseType = NoiseType.Perlin,
            amplitude = 0.15f,
            heightBias = 0f,
            frequency = 0.5f,
            seed = 44,
            octaves = 3,
            lacunarity = 2.2f,
            gain = 0.45f,
            smoothness = 0.25f,
            normalScale = 0.6f,
            tileSize = new Vector2(20, 20),
        });
        lib.profiles.Add(new TerrainMaterialProfile
        {
            name = "Земля",
            description = "Мягкие бугры.",
            noiseType = NoiseType.Billow,
            amplitude = 0.4f,
            heightBias = 0f,
            frequency = 0.2f,
            seed = 33,
            octaves = 4,
            lacunarity = 2f,
            gain = 0.5f,
            smoothness = 0.2f,
            normalScale = 0.9f,
            tileSize = new Vector2(15, 15),
        });
        lib.profiles.Add(new TerrainMaterialProfile
        {
            name = "Камень",
            description = "Террасы с уступами, заметно насыпает вверх.",
            noiseType = NoiseType.Terrace,
            amplitude = 1.2f,
            heightBias = 0.5f,
            frequency = 0.1f,
            seed = 11,
            octaves = 4,
            lacunarity = 2.1f,
            gain = 0.55f,
            sharpness = 1.8f,
            terraceSteps = 5,
            smoothness = 0.15f,
            metallic = 0.05f,
            normalScale = 1.4f,
            tileSize = new Vector2(10, 10),
        });
        lib.profiles.Add(new TerrainMaterialProfile
        {
            name = "Песок",
            description = "Крупные барханы-волны.",
            noiseType = NoiseType.Dune,
            amplitude = 0.8f,
            heightBias = 0.2f,
            frequency = 0.06f,
            seed = 22,
            octaves = 3,
            noiseScale = new Vector2(1f, 0.35f),
            smoothness = 0.4f,
            normalScale = 0.5f,
            tileSize = new Vector2(25, 25),
        });
        return lib;
    }
}