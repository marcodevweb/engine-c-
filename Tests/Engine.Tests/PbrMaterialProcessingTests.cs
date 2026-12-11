using System.Drawing;
using System.Drawing.Imaging;
using System.Text.Json;
using Engine.Assets;
using Xunit;

namespace Engine.Tests;

public sealed class PbrMaterialProcessingTests
{
    [Fact]
    public void ExistingInstalledMaterial_GetsCachedAnalysisAndDerivedMaps()
    {
        string root = Path.Combine(Path.GetTempPath(), "EnginePbrTest", Guid.NewGuid().ToString("N"));
        string textures = Path.Combine(root, "Textures");
        Directory.CreateDirectory(textures);
        try
        {
            using (var bitmap = new Bitmap(4, 4))
            {
                using var graphics = System.Drawing.Graphics.FromImage(bitmap);
                graphics.Clear(Color.FromArgb(160, 120, 80));
                bitmap.Save(Path.Combine(textures, "BaseColor.png"), ImageFormat.Png);
            }
            var document = new PbrMaterialAssetDocument
            {
                Id = "material.test",
                Name = "Test Soil",
                MaterialCategory = nameof(PbrMaterialCategory.Soil),
                Textures = new Dictionary<string, string> { ["BaseColor"] = "Textures/BaseColor.png" }
            };
            File.WriteAllText(Path.Combine(root, "Test Soil.material.json"),
                JsonSerializer.Serialize(document, new JsonSerializerOptions(JsonSerializerDefaults.Web)));

            var processed = PbrMaterialProcessing.EnsureInstalledMaterialProcessed(root);

            Assert.NotNull(processed);
            Assert.Equal(PbrMaterialDocumentMigration.CurrentSchemaVersion, processed!.SchemaVersion);
            Assert.True(processed.Statistics.SourceHashes.ContainsKey("BaseColor"));
            Assert.Equal(4, processed.Statistics.BaseColorWidth);
            Assert.True(processed.Derived.Sha256.ContainsKey("MesoModulation"));
            Assert.True(File.Exists(Path.Combine(textures, "Derived", "MesoModulation.png")));
            Assert.True(File.Exists(Path.Combine(textures, "Derived", "MaterialStatistics.json")));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }
}
