using System;

internal static class CommandLineArgs
{
    public static string ReadValue(string name)
    {
        string[] args = Environment.GetCommandLineArgs();

        for (int i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
            { 
                return args[i + 1]; 
            }
        }

        return null;
    }

    public static bool HasFlag(string name)
    {
        foreach (string arg in Environment.GetCommandLineArgs())
        { 
            if (string.Equals(arg, name, StringComparison.OrdinalIgnoreCase)) 
            { 
                return true; 
            }
        }
        return false;
    }
}
