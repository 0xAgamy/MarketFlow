using MarketFlow.Application.Specifications;

namespace MarketFlow.UnitTests;

public class ProductSpecParamsTests
{
    [Fact]
    public void PageSize_defaults_to_six()
    {
        var specParams = new ProductSpecParams();

        Assert.Equal(6, specParams.PageSize);
    }

    [Theory]
    [InlineData(0, 6)]
    [InlineData(-3, 6)]
    [InlineData(12, 12)]
    [InlineData(100, 50)]
    public void PageSize_is_clamped(int value, int expected)
    {
        var specParams = new ProductSpecParams { PageSize = value };

        Assert.Equal(expected, specParams.PageSize);
    }

    [Fact]
    public void Brands_are_split_on_commas()
    {
        var specParams = new ProductSpecParams { Brands = ["Angular,NetCore"] };

        Assert.Equal(["Angular", "NetCore"], specParams.Brands);
    }

    [Fact]
    public void Types_are_split_on_commas()
    {
        var specParams = new ProductSpecParams { Types = ["Boards,Boots"] };

        Assert.Equal(["Boards", "Boots"], specParams.Types);
    }

    [Fact]
    public void Search_is_lowercased()
    {
        var specParams = new ProductSpecParams { Search = "BOARD" };

        Assert.Equal("board", specParams.Search);
    }
}
