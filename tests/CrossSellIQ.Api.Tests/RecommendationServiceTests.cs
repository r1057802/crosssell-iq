using CrossSellIQ.Api.Services;

namespace CrossSellIQ.Api.Tests;

public class RecommendationServiceTests
{
    private readonly RecommendationService _service = new(new FakeRecommendationRepository());

    [Fact]
    public async Task ValidCustomer_ReturnsRecommendations()
    {
        var result = await _service.GetRecommendationsAsync(FakeRecommendationRepository.CustomerWithHistory);

        Assert.Equal(RecommendationStatus.Success, result.Status);
        Assert.NotNull(result.Response);
        Assert.NotEmpty(result.Response.Recommendations);
        Assert.All(result.Response.Recommendations, r => Assert.Equal(RecommendationService.BaselineReason, r.Reason));
        Assert.NotEmpty(result.Response.Products);
        Assert.Null(result.Response.Message);
    }

    [Fact]
    public async Task PurchasedProductTypes_CanBeRecommendedAgain()
    {
        var result = await _service.GetRecommendationsAsync(
            FakeRecommendationRepository.CustomerWithHistory, RecommendationService.MaxLimit);

        var recommended = result.Response!.Recommendations.Select(r => r.Category).ToList();
        Assert.Contains("Sweater", recommended);
        Assert.Contains("Bag", recommended);
        Assert.Equal(FakeRecommendationRepository.Categories.Count, recommended.Count);
    }

    [Fact]
    public async Task BaselineProducts_AreTheOverallTopProductsSortedByRank()
    {
        var result = await _service.GetRecommendationsAsync(FakeRecommendationRepository.CustomerWithHistory);

        Assert.Equal(["0372860", "0706016", "0901330"], result.Response!.Products.Select(p => p.ProductCode));
        Assert.Equal([1, 2, 3], result.Response.Products.Select(p => p.Rank));
        Assert.All(result.Response.Products, p => Assert.Equal(RecommendationService.BaselineReason, p.Reason));
    }

    [Fact]
    public async Task Recommendations_AreSortedByScoreThenCategory()
    {
        var result = await _service.GetRecommendationsAsync(
            FakeRecommendationRepository.CustomerWithoutHistory, RecommendationService.MaxLimit);

        Assert.Equal(
            ["Sweater", "Trousers", "Bag", "Bikini top", "Sneakers", "Belt"],
            result.Response!.Recommendations.Select(r => r.Category));
    }

    [Fact]
    public async Task Products_BelongToTheirCategory_AndAreSortedByRank()
    {
        var result = await _service.GetRecommendationsAsync(
            FakeRecommendationRepository.CustomerWithHistory, RecommendationService.MaxLimit);

        var sneakers = result.Response!.Recommendations.Single(r => r.Category == "Sneakers");
        Assert.Equal(["0901330", "0916256", "0898886"], sneakers.Products.Select(p => p.ProductCode));

        var trousers = result.Response.Recommendations.Single(r => r.Category == "Trousers");
        Assert.Equal(["0706016"], trousers.Products.Select(p => p.ProductCode));
    }

    [Fact]
    public async Task CategoryWithoutRecentProducts_HasEmptyProductList()
    {
        var result = await _service.GetRecommendationsAsync(
            FakeRecommendationRepository.CustomerWithHistory, RecommendationService.MaxLimit);

        Assert.Empty(result.Response!.Recommendations.Single(r => r.Category == "Belt").Products);
    }

    [Fact]
    public async Task Limit_CapsTheNumberOfRecommendations()
    {
        var result = await _service.GetRecommendationsAsync(FakeRecommendationRepository.CustomerWithoutHistory, limit: 2);

        Assert.Equal(2, result.Response!.Recommendations.Count);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(RecommendationService.MaxLimit + 1)]
    public async Task LimitOutsideRange_IsInvalid(int limit)
    {
        var result = await _service.GetRecommendationsAsync(FakeRecommendationRepository.CustomerWithHistory, limit);

        Assert.Equal(RecommendationStatus.InvalidLimit, result.Status);
    }

    [Fact]
    public async Task UnknownCustomer_IsNotFound()
    {
        var result = await _service.GetRecommendationsAsync(FakeRecommendationRepository.UnknownCustomer);

        Assert.Equal(RecommendationStatus.CustomerNotFound, result.Status);
        Assert.Null(result.Response);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("abc")]
    [InlineData("gggggggggggggggggggggggggggggggggggggggggggggggggggggggggggggggg")]
    [InlineData("' OR 1=1 --")]
    public async Task InvalidCustomerId_IsRejectedBeforeQueryingData(string? customerId)
    {
        var result = await _service.GetRecommendationsAsync(customerId);

        Assert.Equal(RecommendationStatus.InvalidCustomerId, result.Status);
    }

    [Fact]
    public async Task CustomerId_IsTrimmedAndLowercased()
    {
        var result = await _service.GetRecommendationsAsync($"  {FakeRecommendationRepository.CustomerWithHistory.ToUpperInvariant()} ");

        Assert.Equal(RecommendationStatus.Success, result.Status);
        Assert.Equal(FakeRecommendationRepository.CustomerWithHistory, result.Response!.CustomerId);
    }

    [Fact]
    public async Task CustomerWithoutRecommendableHistory_GetsPopularCategoriesAndMessage()
    {
        var result = await _service.GetRecommendationsAsync(FakeRecommendationRepository.CustomerWithoutHistory);

        Assert.Equal(RecommendationStatus.Success, result.Status);
        Assert.Equal("Sweater", result.Response!.Recommendations[0].Category);
        Assert.Empty(result.Response.PurchasedCategories);
        Assert.Equal(RecommendationService.NoRecommendableHistoryMessage, result.Response.Message);
    }

    [Fact]
    public async Task Personalized_UsesModelRanking_IncludingPurchasedProductTypes()
    {
        var result = await _service.GetRecommendationsAsync(
            FakeRecommendationRepository.CustomerWithHistory, mode: RecommendationService.PersonalizedMode);

        Assert.Equal(RecommendationStatus.Success, result.Status);
        Assert.Equal(RecommendationService.PersonalizedMode, result.Response!.Mode);
        // Model order; "Sweater" was bought before and stays in the list.
        Assert.Equal(["Bikini top", "Sweater", "Sneakers", "Trousers", "Belt"], result.Response.Recommendations.Select(r => r.Category));
        Assert.Null(result.Response.Message);
    }

    [Fact]
    public async Task Personalized_UsesModelProductsAndReasonTexts()
    {
        var result = await _service.GetRecommendationsAsync(
            FakeRecommendationRepository.CustomerWithHistory, mode: RecommendationService.PersonalizedMode);

        var response = result.Response!;
        Assert.Equal(["0372860", "0222222", "0333333"], response.Products.Select(p => p.ProductCode));
        Assert.Equal(RecommendationService.ReasonTexts["bought_before"], response.Products[0].Reason);
        Assert.Equal(RecommendationService.ReasonTexts["similar_customers"], response.Recommendations[0].Reason);
        // The products inside a product type are the popular products of that type.
        Assert.Equal(["0372860"], response.Recommendations[1].Products.Select(p => p.ProductCode));
        // An unknown reason code falls back to the baseline text instead of failing.
        Assert.Equal(RecommendationService.BaselineReason, response.Recommendations[4].Reason);
    }

    [Fact]
    public async Task Personalized_WithoutModelProducts_UsesBaselineProducts()
    {
        var result = await _service.GetRecommendationsAsync(
            FakeRecommendationRepository.CustomerWithoutModelProducts, mode: RecommendationService.PersonalizedMode);

        Assert.Equal(RecommendationService.PersonalizedMode, result.Response!.Mode);
        Assert.Equal(["0372860", "0706016", "0901330"], result.Response.Products.Select(p => p.ProductCode));
    }

    [Fact]
    public async Task Personalized_RespectsLimit()
    {
        var result = await _service.GetRecommendationsAsync(
            FakeRecommendationRepository.CustomerWithHistory, limit: 2, mode: RecommendationService.PersonalizedMode);

        Assert.Equal(["Bikini top", "Sweater"], result.Response!.Recommendations.Select(r => r.Category));
    }

    [Fact]
    public async Task Personalized_WithoutModelResult_FallsBackToBaseline()
    {
        var result = await _service.GetRecommendationsAsync(
            FakeRecommendationRepository.CustomerWithoutHistory, mode: RecommendationService.PersonalizedMode);

        Assert.Equal(RecommendationStatus.Success, result.Status);
        Assert.Equal(RecommendationService.BaselineMode, result.Response!.Mode);
        Assert.Equal("Sweater", result.Response.Recommendations[0].Category);
        Assert.Equal(RecommendationService.NoRecommendableHistoryMessage, result.Response.Message);
    }

    [Fact]
    public async Task Baseline_IsTheDefaultMode()
    {
        var result = await _service.GetRecommendationsAsync(FakeRecommendationRepository.CustomerWithHistory);

        Assert.Equal(RecommendationService.BaselineMode, result.Response!.Mode);
        Assert.Equal("Sweater", result.Response.Recommendations[0].Category);
    }

    [Theory]
    [InlineData("random")]
    [InlineData("")]
    public async Task UnknownMode_IsInvalid(string mode)
    {
        var result = await _service.GetRecommendationsAsync(FakeRecommendationRepository.CustomerWithHistory, mode: mode);

        Assert.Equal(RecommendationStatus.InvalidMode, result.Status);
    }
}
