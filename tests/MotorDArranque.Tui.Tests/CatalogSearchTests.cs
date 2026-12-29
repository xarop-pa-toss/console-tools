using MotorDArranque.Tui.Menus;

namespace MotorDArranque.Tui.Tests;

public class CatalogSearchTests
{
    [Fact]
    public void StatusText_NamesTheTrimmedQuery_AndCarriesTheCancelHint()
    {
        Assert.Equal(
            "A procurar 'git' no catálogo... · q / Ctrl+C cancela",
            CatalogSearch.StatusText("  git  "));
    }
}
