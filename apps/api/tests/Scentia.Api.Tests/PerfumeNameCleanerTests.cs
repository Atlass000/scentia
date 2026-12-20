using Scentia.Catalog.Application;

namespace Scentia.Api.Tests;

public sealed class PerfumeNameCleanerTests
{
    [Theory]
    [InlineData("100 Ml Yara Women Eau De Parfum Spray", "Yara Women Eau de Parfum")]
    [InlineData("1 Million Eau de Toilette 100 ml", "1 Million Eau de Toilette")]
    [InlineData("Sauvage Eau de Parfum 3.4 fl. oz", "Sauvage Eau de Parfum")]
    [InlineData("Sauvage Eau de Parfum 3.4 fl oz", "Sauvage Eau de Parfum")]
    [InlineData("Sauvage 3,4 FL. OZ. Eau de Toilette", "Sauvage Eau de Toilette")]
    [InlineData("Aventus 50ml", "Aventus")]
    [InlineData("Aventus 50 ML Spray", "Aventus")]
    [InlineData("Terre 1.7 oz", "Terre")]
    [InlineData("Cologne Intense 500 cl", "Cologne Intense")]
    [InlineData("Eau Fraiche 1 L", "Eau Fraiche")]
    [InlineData("Black Opium Vaporisateur", "Black Opium")]
    [InlineData("Black Opium Vapo 90 ml", "Black Opium")]
    [InlineData("Black Opium Natural Spray", "Black Opium")]
    [InlineData("Natural Spray Black Opium", "Black Opium")]
    [InlineData("Natural Instinct", "Natural Instinct")]
    [InlineData("Spray Fever", "Fever")]
    [InlineData("Chanel No 5 L'Eau", "Chanel No 5 L'Eau")]
    [InlineData("No 5 L Eau", "No 5 L Eau")]
    [InlineData("212 VIP Men EDT 100ml", "212 VIP Men EDT")]
    [InlineData("Libre EDP", "Libre EDP")]
    [InlineData("Libre Edp Edp", "Libre EDP")]
    [InlineData("EAU DE PARFUM Libre", "Eau de Parfum Libre")]
    [InlineData("Libre eau  de   parfum", "Libre Eau de Parfum")]
    [InlineData("Libre Eau de Parfum Eau de Parfum", "Libre Eau de Parfum")]
    [InlineData("Libre Eau de Parfum EDP", "Libre Eau de Parfum")]
    [InlineData("Libre EDT Eau de Parfum", "Libre EDT Eau de Parfum")]
    [InlineData("Fahrenheit Parfum Extreme", "Fahrenheit Parfum Extreme")]
    [InlineData("Opium Parfum Parfum", "Opium Parfum")]
    [InlineData("Dior Eau de Cologne 200 ml", "Dior Eau de Cologne")]
    [InlineData("Eau de Cologne Spray 4711", "Eau de Cologne 4711")]
    [InlineData("- Aventus -", "Aventus")]
    [InlineData("/ Aventus / 100 ml /", "Aventus")]
    [InlineData("Aventus, 100 ml,", "Aventus")]
    [InlineData("Aventus + 50ml +", "Aventus")]
    [InlineData("Aventus (100 ml)", "Aventus")]
    [InlineData("Aventus () Intense", "Aventus Intense")]
    [InlineData("Aventus [100 ml]", "Aventus")]
    [InlineData("Aventus - 100 ml - Intense", "Aventus - Intense")]
    [InlineData("  Aventus   Intense  ", "Aventus Intense")]
    [InlineData("L'HOMME IDEAL", "L'Homme Ideal")]
    [InlineData("BLEU DE CHANEL", "Bleu DE Chanel")]
    [InlineData("SAUVAGE Elixir", "Sauvage Elixir")]
    [InlineData("Aventus III", "Aventus III")]
    [InlineData("XIII Parfum", "XIII Parfum")]
    [InlineData("VIVID Rose", "Vivid Rose")]
    [InlineData("Le Male", "Le Male")]
    [InlineData("1 Million", "1 Million")]
    [InlineData("Eau Sauvage 4 Ml", "Eau Sauvage")]
    [InlineData("Blue 4mlx", "Blue 4mlx")]
    [InlineData("Sprayground", "Sprayground")]
    public void Cleans_names(string input, string expected) => Assert.Equal(expected, PerfumeNameCleaner.Clean(input));

    [Theory]
    [InlineData("100 ml")]
    [InlineData("Spray")]
    [InlineData("  50ml Spray  ")]
    [InlineData("A")]
    [InlineData("()")]
    [InlineData("-")]
    public void Keeps_the_trimmed_original_when_nothing_useful_is_left(string input) => Assert.Equal(input.Trim(), PerfumeNameCleaner.Clean(input));

    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("   ", "")]
    public void Empty_input_gives_empty(string? input, string expected) => Assert.Equal(expected, PerfumeNameCleaner.Clean(input));

    [Theory]
    [InlineData("100 Ml Yara Women Eau De Parfum Spray")]
    [InlineData("1 Million Eau de Toilette 100 ml")]
    [InlineData("L'HOMME IDEAL EDP EDP 3.4 fl. oz")]
    [InlineData("Natural Spray - 50 ml - / Aventus ()")]
    [InlineData("- Eau de Cologne Eau De Cologne +")]
    [InlineData("Parfum Parfum PARFUM")]
    [InlineData("100 ml")]
    public void Is_idempotent_and_never_longer(string input)
    {
        var once = PerfumeNameCleaner.Clean(input);
        Assert.Equal(once, PerfumeNameCleaner.Clean(once));
        Assert.True(once.Length <= input.Trim().Length);
    }

    [Theory]
    [InlineData("100 ml =cmd")]
    [InlineData("- +1+1")]
    public void Cleaning_never_hides_a_formula_start_from_the_csv_rule(string name)
    {
        var csv = $"name,brand,licence\r\n\"{name}\",Maison,CC0\r\n";
        var result = CsvCatalogImport.Parse("t", csv, DateTimeOffset.UnixEpoch);
        Assert.True(result.Ok);
        Assert.DoesNotContain(result.Records, r => CsvCatalogImport.IsFormula(r.Name));
        if (CsvCatalogImport.IsFormula(PerfumeNameCleaner.Clean(name))) Assert.Empty(result.Records);
    }

    [Fact]
    public void Csv_import_cleans_the_name_but_not_the_brand_and_ids_follow_the_cleaned_name()
    {
        const string csv = "name,brand,licence\r\n100 Ml Yara Eau De Parfum Spray,LATTAFA PERFUMES 100 ml,CC0\r\nYara Eau de Parfum,LATTAFA PERFUMES 100 ml,CC0\r\n";
        var r = CsvCatalogImport.Parse("t", csv, DateTimeOffset.UnixEpoch);
        Assert.Equal(["Yara Eau de Parfum", "Yara Eau de Parfum"], r.Records.Select(x => x.Name));
        Assert.Equal("LATTAFA PERFUMES 100 ml", r.Records[0].Brand);
        Assert.Equal(r.Records[0].SourceId, r.Records[1].SourceId);
    }

    [Fact]
    public void A_formula_cell_is_still_refused_after_cleaning_is_considered()
    {
        var r = CsvCatalogImport.Parse("t", "name,brand,licence\r\n=1+1 100 ml,Maison,CC0\r\n", DateTimeOffset.UnixEpoch);
        Assert.Empty(r.Records);
        Assert.Equal("formula", r.Issues[0].Reason);
    }
}
