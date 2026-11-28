using LegalDesk.Modules.Legal.Domain;

namespace LegalDesk.Legal.Tests;

public sealed class TaxIdTests
{
    [Theory]
    [InlineData("529.982.247-25")]
    [InlineData("52998224725")]
    public void Valid_CPFs_are_accepted(string cpf) => Assert.True(TaxId.IsValidCpf(cpf));

    [Theory]
    [InlineData("529.982.247-26")] // wrong check digit
    [InlineData("111.111.111-11")] // all digits equal
    [InlineData("5299822472")] // too short
    [InlineData("52998224A25")] // letters are not allowed in a CPF
    public void Invalid_CPFs_are_refused(string cpf) => Assert.False(TaxId.IsValidCpf(cpf));

    [Theory]
    [InlineData("11.222.333/0001-81")] // numeric CNPJ
    [InlineData("12.ABC.345/01DE-35")] // alphanumeric CNPJ, the Receita Federal's worked example (IN RFB 2.229/2024)
    [InlineData("12.abc.345/01de-35")] // lower case is normalized
    public void Valid_CNPJs_are_accepted(string cnpj) => Assert.True(TaxId.IsValidCnpj(cnpj));

    [Theory]
    [InlineData("11.222.333/0001-82")]
    [InlineData("12.ABC.345/01DE-36")]
    [InlineData("00.000.000/0000-00")]
    [InlineData("12.ABC.345/01DE-3A")] // check digits are always numeric
    [InlineData("11.222.333/0001")]
    public void Invalid_CNPJs_are_refused(string cnpj) => Assert.False(TaxId.IsValidCnpj(cnpj));

    [Fact]
    public void Normalizing_removes_punctuation_and_upper_cases() =>
        Assert.Equal("12ABC34501DE35", TaxId.Normalize(" 12.abc.345/01de-35 "));
}
