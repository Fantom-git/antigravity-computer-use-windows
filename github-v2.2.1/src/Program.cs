using System;

namespace ComputerUse
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            NativeMethods.EnableDpiAwareness();

            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    if (string.Equals(args[i], "--mcp", StringComparison.OrdinalIgnoreCase))
                    {
                        McpServer.Run();
                        return 0;
                    }
                }
            }

            return CliRouter.Run(args ?? new string[0]);
        }
    }
}
