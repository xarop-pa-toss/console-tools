using System.Reflection;
using MotorDArranque.Tui.Utils;
using Microsoft.Extensions.Logging;
using MotorDArranque.Tui.Modelos;
using Spectre.Console;

namespace MotorDArranque.Tui.Modulos;

public class MenuHandler(ILogger<MenuHandler> logger)
{
    private readonly ILogger<MenuHandler> _logger = logger;

    public void Handle(Resultado resultado, bool silent = false, bool limparEcra = false)
    {
        AnsiConsole.WriteLine();
        _logger.MyLogInfo(resultado.Info, tambemConsola: !silent);
        _logger.MyLogInfo(resultado.Aviso, tambemConsola: !silent);
        _logger.MyLogInfo(resultado.Erro, tambemConsola: !silent);
        AnsiConsole.WriteLine();
        
        if (limparEcra)
        {
            AnsiConsole.Markup("[bold]Enter[/] para continuar...");
            Console.Read();
            AnsiConsole.Clear();
        }
    }
}
