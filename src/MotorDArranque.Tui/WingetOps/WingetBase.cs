using System.Runtime.CompilerServices;
using MotorDArranque.Tui.Utils;
using MotorDArranque.Tui.Modelos;
using Spectre.Console;

namespace MotorDArranque.Tui.WingetOps
{
    internal static class WingetBase
    {
        static string jsonFullPath = Path.Combine(AppPaths.AppDirInUserTemp, "winget_instalados.json");

        public static async Task<List<ProgramInfo>> GetListaProgramasAsync()
        {
            List<ProgramInfo> listaProgramas = new List<ProgramInfo>();

            // Get installed IDs and installed versions
            await AnsiConsole.Status()
                .Spinner(Spinner.Known.Sand)
                .SpinnerStyle(Style.Parse("bold turquoise2"))
                .StartAsync("A encontrar programas instalados...", async ctx =>
                {
                    try
                    {
                        listaProgramas = await GetProgramasInstaladosAsync();
                    }
                    catch (Exception e)
                    {
                        AnsiConsole.MarkupLine(e.Message);
                    }

                    Thread.Sleep(200);
                });
            
            if (listaProgramas.Count == 0)
            {
                throw new FileNotFoundException("Não foram encontrados programas instalados pelo Winget.");
            }
            AnsiConsole.Markup($"[violet]:check_mark:Encontrados {listaProgramas.Count} programas.[/]");
            
            // Get names and available update versions for previously found programs
            await AnsiConsole.Progress()
                .AutoClear(false)
                .StartAsync(async ctx =>
                {
                    var semaforo = new SemaphoreSlim(4);
                    List<string> processErrors = new List<string>();
                    
                    var progressTask = ctx.AddTask("A procurar actualizações...", maxValue: listaProgramas.Count);

                    var tasks = listaProgramas.Select(async prog =>
                    {
                        await semaforo.WaitAsync();
                        try
                        {
                            await GetVersoesDisponiveisAsync(prog);
                        }
                        catch (Exception e)
                        {
                            processErrors.Add(e.Message);
                            prog.AvailableVersion = "[red]erro";
                            prog.AvailableVersion = prog.Id;
                        }
                        finally
                        {
                            progressTask.Increment(1);
                            progressTask.Description = prog.Id;
                            semaforo.Release();
                        }
                    });
                    
                    await Task.WhenAll(tasks);
                });
            AnsiConsole.Markup("[violet]:check_mark:A procurar actualizações.[/]");

            return listaProgramas
                .OrderByDescending(x => x.InstalledVersion != x.AvailableVersion)
                .ThenBy(x => x.Name)
                .ToList();
        }

        private static async Task<List<ProgramInfo>> GetProgramasInstaladosAsync()
        {
            var resultado = await ConsoleUtils.CorrerProcessoAsync(
                "winget",
                $"export --include-versions --output \"{jsonFullPath}\""
            );

            if (!File.Exists(jsonFullPath))
            {
                throw new FileNotFoundException("Lista de Programas obtida com sucesso mas JSON não foi escrito." +
                                                $"\nTem permissões de escrita na pasta [link]{Path.GetDirectoryName(jsonFullPath)}[/]?");
            }

            return ConsoleUtils.ParseExportJsonParaListaProgramas(jsonFullPath);
        }

        private static async Task GetVersoesDisponiveisAsync(ProgramInfo prog)
        {
            var resultadoProcesso = await ConsoleUtils.CorrerProcessoAsync(
                "winget",
                $"show --id {prog.Id}",
                true
            );

            string stdout = resultadoProcesso.StdOut;
            // As primeiras duas linhas do winget show têm o formato:
            // Found SumatraPDF [SumatraPDF.SumatraPDF]
            // Version: 3.5.2
            // No entanto, a primeira tem uma quantidade grande de \r, - e espaço em branco, pelo que se lida com a primeira linha separadamente
            string? nome = null;
            string? versao = null;

            var linhasEnumerator = stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries).GetEnumerator();
            if (linhasEnumerator.MoveNext())
            {
                string l = linhasEnumerator.Current.ToString();
                int foundIndex = l.IndexOf("Found");

                if (foundIndex >= 0 && nome == null)
                {
                    int charAmountRemove = foundIndex + "Found".Length;
                    nome = l.Substring(charAmountRemove, l.IndexOf('[') - charAmountRemove).Trim();
                }
            }

            while (linhasEnumerator.MoveNext())
            {
                string l = linhasEnumerator.Current.ToString();
                if (versao == null && l.Trim().StartsWith("Version:"))
                    versao = l.Replace("Version:", "").Trim();

                if (nome != null && versao != null)
                {
                    prog.Name = nome;
                    prog.AvailableVersion = versao;
                    break;
                }
            }
        }

        public static async Task ExportarListaAsync(string jsonExportPath)
        {
            //
            //TODO: Exportar Pacote para formato JSON "winget export"
            //await AnsiConsole.Status()
            //    .Spinner(Spinner.Known.Sand)
            //    .SpinnerStyle(Style.Parse("bold turquoise2"))
            //    .StartAsync("", async ctx =>
            //    {
            //        await Utils.CorrerProcessoAsync(
            //            "winget",
            //            $"export --include-versions --output \"{jsonExportPath}\""
            //        );

            //        Thread.Sleep(200);
            //        AnsiConsole.Markup("[violet]:check_mark:A encontrar programas instalados.[/]");
            //    });
        }

        public static async Task ImportarListaAsync(string jsonImportPath)
        {
            //TODO: Criar novo Pacote a partir de um JSON "winget export"
        }
    }
}
