using NUnit.Framework;
using TestProject.Config;

namespace TestProject.Tests;

[TestFixture, Category("Unit")]
public sealed class SiteCatalogTests
{
    [TestCase("WordPress", "https://dev.emeli.in.ua/wp-json/wp/v2/")]
    [TestCase("DemoQA", "https://demoqa.com/automation-practice-form")]
    [TestCase("Finmore", "https://finmore.netlify.app/")]
    public void FixedSiteRetainsItsApprovedTarget(string site, string expected) =>
        Assert.That(SiteCatalog.FixedUri(site).AbsoluteUri, Is.EqualTo(expected));

    [TestCase("Unknown"), TestCase("Premier"), TestCase("")]
    public void UnknownOrEnvironmentBasedSiteCannotFallBackToAnotherSite(string site) =>
        Assert.Throws<InvalidOperationException>(() => SiteCatalog.FixedUri(site));
}
