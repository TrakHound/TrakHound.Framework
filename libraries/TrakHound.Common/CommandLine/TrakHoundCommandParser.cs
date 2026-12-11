// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace TrakHound.CommandLine
{
    /// <summary>
    /// Runs the command that matches the command line (ex. "config set worker my-worker --param interval=5000"). Commands are methods with a
    /// CommandAttribute in classes with a CommandGroupAttribute, and their parameters are read from the arguments by their CommandParameterAttribute
    /// (positional) and CommandOptionAttribute (--name). Used by the TrakHound CLI ('th') and the Instance executable ('trakhound')
    /// </summary>
    public class TrakHoundCommandParser
    {
        public const int SuccessExitCode = 0;
        public const int ErrorExitCode = 1;
        public const int UsageExitCode = 2;

        private const string _regexPattern = "(\"[^\"]*\"|[^\\s\"]+)";
        private static readonly Regex _regex = new Regex(_regexPattern);

        private static readonly string[] _helpArgs = new string[] { "/?", "-h", "--help" };

        private readonly Type[] _groupTypes;


        /// <summary>
        /// The name the program is run with (ex. "th"), for the help text
        /// </summary>
        public string ProgramName { get; }

        /// <summary>
        /// The top level command that runs when no command is given, or the first argument is an option (ex. "run"). When null, the help is shown instead
        /// </summary>
        public string DefaultCommand { get; set; }


        public TrakHoundCommandParser(string programName, Assembly assembly)
            : this(programName, assembly.GetTypes()) { }

        public TrakHoundCommandParser(string programName, IEnumerable<Type> types)
        {
            ProgramName = programName;
            _groupTypes = (types ?? Enumerable.Empty<Type>())
                .Where(o => o.GetCustomAttribute<CommandGroupAttribute>() != null)
                .OrderBy(o => o.GetCustomAttribute<CommandGroupAttribute>().Name ?? "")
                .ToArray();
        }


        /// <summary>
        /// Split a single command line string into args (used by an interactive console)
        /// </summary>
        public static string[] Tokenize(string command)
        {
            var args = new List<string>();
            if (!string.IsNullOrEmpty(command))
            {
                foreach (Match match in _regex.Matches(command))
                {
                    var value = match.Groups[1].Value;
                    if (value.Length > 1 && value.StartsWith('"') && value.EndsWith('"')) value = value.Substring(1, value.Length - 2);
                    args.Add(value);
                }
            }
            return args.ToArray();
        }

        /// <summary>
        /// Whether the arguments name a command (and aren't asking for help), so a program can tell its own commands from the default command's arguments
        /// </summary>
        public bool IsCommand(string[] args)
        {
            return args != null && args.Length > 0 && FindCommand(args) != null;
        }

        /// <summary>
        /// Runs the command. Returns the process Exit Code : 0 on success, 1 when the command failed, 2 when the arguments are wrong
        /// </summary>
        public async Task<int> Run(string[] args, TrakHoundCommandContext context = null)
        {
            args ??= Array.Empty<string>();
            context ??= new TrakHoundCommandContext();

            // Help ("help [command]", "[command] --help", "[command] /?")
            if (args.Length > 0 && args[0] == "help")
            {
                return Help(args.Skip(1).ToArray(), context);
            }
            if (args.Length > 0 && _helpArgs.Contains(args[args.Length - 1]))
            {
                return Help(args.Take(args.Length - 1).ToArray(), context);
            }

            try
            {
                var match = FindCommand(args);
                if (match == null && DefaultCommand != null && (args.Length == 0 || args[0].StartsWith('-')))
                {
                    var defaultMethod = FindTopLevelCommand(DefaultCommand);
                    if (defaultMethod != null) match = new CommandMethodMatch(defaultMethod, 0);
                }

                if (match == null)
                {
                    if (args.Length == 0)
                    {
                        PrintHelp(context);
                        return SuccessExitCode;
                    }

                    throw new CommandException($"Unknown Command : {string.Join(' ', args)}");
                }

                var commandParameters = GetCommandParameters(match.Method, match.ArgIndex, args, context);

                return await Invoke(match.Method, commandParameters, context);
            }
            catch (CommandException ex)
            {
                context.Error.WriteLine($"Error : {ex.Message}");
                context.Error.WriteLine($"Run '{ProgramName} help' to list the available commands");
                return UsageExitCode;
            }
            catch (Exception ex)
            {
                context.Error.WriteLine($"Error : {ex.Message}");
                return ErrorExitCode;
            }
        }

        private int Help(string[] args, TrakHoundCommandContext context)
        {
            if (args.Length == 0)
            {
                PrintHelp(context);
                return SuccessExitCode;
            }

            var methodMatch = FindCommand(args);
            if (methodMatch != null)
            {
                PrintHelp(methodMatch.Method, context);
                return SuccessExitCode;
            }

            foreach (var type in _groupTypes)
            {
                if (MatchGroup(type, args) > 0)
                {
                    PrintHelp(type, context);
                    return SuccessExitCode;
                }
            }

            context.Error.WriteLine($"Error : Unknown Command : {string.Join(' ', args)}");
            PrintHelp(context);
            return UsageExitCode;
        }


        private CommandMethodMatch FindCommand(string[] args)
        {
            CommandMethodMatch bestMatch = null;
            foreach (var type in _groupTypes)
            {
                var groupIndex = MatchGroup(type, args);
                if (groupIndex < 0) continue;

                // Use the longest matching Command Name (ex. "set-variable" vs "set")
                foreach (var method in GetCommandMethods(type))
                {
                    var commandAttribute = method.GetCustomAttribute<CommandAttribute>();
                    var argIndex = MatchNames(commandAttribute.Name, args, groupIndex);
                    if (argIndex > 0 && (bestMatch == null || argIndex > bestMatch.ArgIndex))
                    {
                        bestMatch = new CommandMethodMatch(method, argIndex);
                    }
                }
            }
            return bestMatch;
        }

        private MethodInfo FindTopLevelCommand(string name)
        {
            return _groupTypes
                .Where(o => string.IsNullOrEmpty(o.GetCustomAttribute<CommandGroupAttribute>().Name))
                .SelectMany(GetCommandMethods)
                .FirstOrDefault(o => o.GetCustomAttribute<CommandAttribute>().Name == name);
        }

        /// <summary>
        /// Returns the index of the arg after the Group's name (0 for a Group of top level commands), or -1 if the args aren't in the Group
        /// </summary>
        private static int MatchGroup(Type type, string[] args)
        {
            var name = type.GetCustomAttribute<CommandGroupAttribute>()?.Name;
            if (string.IsNullOrEmpty(name)) return 0;

            return MatchNames(name, args, 0);
        }

        /// <summary>
        /// Match a (space separated) command name against the args starting at startIndex.
        /// Returns the index of the next arg after the match, or -1 if not matched
        /// </summary>
        private static int MatchNames(string name, string[] args, int startIndex)
        {
            if (string.IsNullOrEmpty(name)) return -1;

            var argIndex = startIndex;
            foreach (var matchName in name.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (argIndex >= args.Length || args[argIndex] != matchName) return -1;
                argIndex++;
            }

            return argIndex;
        }

        private static IEnumerable<MethodInfo> GetCommandMethods(Type type)
        {
            return type.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance)
                .Where(o => o.GetCustomAttribute<CommandAttribute>() != null);
        }


        private static async Task<int> Invoke(MethodInfo method, object[] parameters, TrakHoundCommandContext context)
        {
            object result;
            try
            {
                object target = null;
                if (!method.IsStatic)
                {
                    // A command class can take the Context in its constructor, so its helpers can write to it
                    var contextConstructor = method.DeclaringType.GetConstructor(new[] { typeof(TrakHoundCommandContext) });
                    target = contextConstructor != null ? contextConstructor.Invoke(new object[] { context }) : Activator.CreateInstance(method.DeclaringType);
                }

                result = method.Invoke(target, parameters);
                if (result is Task task)
                {
                    await task;
                    var resultProperty = task.GetType().GetProperty("Result");
                    result = method.ReturnType.IsGenericType ? resultProperty?.GetValue(task) : null;
                }
            }
            catch (TargetInvocationException ex) when (ex.InnerException != null)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
                throw;
            }

            switch (result)
            {
                case bool success: return success ? SuccessExitCode : ErrorExitCode;
                case int exitCode: return exitCode;
                default: return SuccessExitCode;
            }
        }

        private static object[] GetCommandParameters(MethodInfo method, int argumentIndex, string[] args, TrakHoundCommandContext context)
        {
            var parameters = method.GetParameters();
            var values = new object[parameters.Length];
            var isSet = new bool[parameters.Length];

            var positionalParameters = new Queue<int>();
            var options = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            for (var i = 0; i < parameters.Length; i++)
            {
                var parameter = parameters[i];

                if (parameter.ParameterType == typeof(TrakHoundCommandContext))
                {
                    values[i] = context;
                    isSet[i] = true;
                    continue;
                }

                values[i] = parameter.HasDefaultValue ? parameter.DefaultValue : null;

                if (parameter.GetCustomAttribute<CommandParameterAttribute>() != null)
                {
                    positionalParameters.Enqueue(i);
                }

                var optionAttribute = parameter.GetCustomAttribute<CommandOptionAttribute>();
                if (optionAttribute != null)
                {
                    // Accept --kebab-case (preferred) and --camelCase
                    options[$"--{parameter.Name.ToKebabCase()}"] = i;
                    options[$"--{parameter.Name.ToCamelCase()}"] = i;
                    if (!string.IsNullOrEmpty(optionAttribute.Alias)) options[optionAttribute.Alias] = i;
                }
            }

            // Options and Parameters can be specified in any order
            var argIndex = argumentIndex;
            while (argIndex < args.Length)
            {
                var arg = args[argIndex++];

                if (arg.StartsWith('-') && arg.Length > 1 && !double.TryParse(arg, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
                {
                    // Support "--name=value"
                    string inlineValue = null;
                    var name = arg;
                    var equalsIndex = arg.IndexOf('=');
                    if (equalsIndex > 0)
                    {
                        name = arg.Substring(0, equalsIndex);
                        inlineValue = arg.Substring(equalsIndex + 1);
                    }

                    if (!options.TryGetValue(name, out var parameterIndex))
                    {
                        throw new CommandException($"Unknown Option : {name}");
                    }

                    var parameter = parameters[parameterIndex];
                    var parameterType = Nullable.GetUnderlyingType(parameter.ParameterType) ?? parameter.ParameterType;

                    string value;
                    if (inlineValue != null)
                    {
                        value = inlineValue;
                    }
                    else if (parameterType == typeof(bool))
                    {
                        // A bool option with no value is 'true', but an explicit 'true/false' can follow it
                        value = "true";
                        if (argIndex < args.Length && bool.TryParse(args[argIndex], out _)) value = args[argIndex++];
                    }
                    else
                    {
                        if (argIndex >= args.Length) throw new CommandException($"Missing value for Option : {name}");
                        value = args[argIndex++];
                    }

                    if (parameterType == typeof(string[]))
                    {
                        // A string[] option can be repeated (ex. --param a=1 --param b=2)
                        var existing = isSet[parameterIndex] ? (string[])values[parameterIndex] : Array.Empty<string>();
                        values[parameterIndex] = existing.Append(value).ToArray();
                    }
                    else
                    {
                        values[parameterIndex] = ConvertValue(value, parameter, name);
                    }
                    isSet[parameterIndex] = true;
                }
                else
                {
                    if (positionalParameters.Count == 0)
                    {
                        throw new CommandException($"Unexpected Argument : {arg}");
                    }

                    var parameterIndex = positionalParameters.Dequeue();
                    values[parameterIndex] = ConvertValue(arg, parameters[parameterIndex], parameters[parameterIndex].Name);
                    isSet[parameterIndex] = true;
                }
            }

            for (var i = 0; i < parameters.Length; i++)
            {
                if (!isSet[i] && !parameters[i].HasDefaultValue)
                {
                    throw new CommandException($"Missing required Parameter : {parameters[i].Name}");
                }
            }

            return values;
        }

        private static object ConvertValue(string value, ParameterInfo parameter, string name)
        {
            var targetType = Nullable.GetUnderlyingType(parameter.ParameterType) ?? parameter.ParameterType;

            try
            {
                if (targetType == typeof(string)) return value;
                if (targetType.IsEnum) return Enum.Parse(targetType, value, true);
                return Convert.ChangeType(value, targetType, CultureInfo.InvariantCulture);
            }
            catch
            {
                throw new CommandException($"Invalid value for {name} : '{value}' (expected {targetType.Name})");
            }
        }


        private void PrintHelp(TrakHoundCommandContext context)
        {
            var output = context.Out;
            output.WriteLine($"Usage : {ProgramName} [group] [command] [parameters] [options]");
            if (DefaultCommand != null) output.WriteLine($"With no command, '{ProgramName} {DefaultCommand}' runs");
            output.WriteLine();

            foreach (var type in _groupTypes)
            {
                var groupAttribute = type.GetCustomAttribute<CommandGroupAttribute>();
                if (!string.IsNullOrEmpty(groupAttribute.Name))
                {
                    output.WriteLine(string.Format("  {0,-16} {1}", groupAttribute.Name, groupAttribute.Description));
                    foreach (var method in GetCommandMethods(type))
                    {
                        var commandAttribute = method.GetCustomAttribute<CommandAttribute>();
                        output.WriteLine(string.Format("      {0,-16} {1}", commandAttribute.Name, commandAttribute.Description));
                    }
                }
                else
                {
                    foreach (var method in GetCommandMethods(type))
                    {
                        var commandAttribute = method.GetCustomAttribute<CommandAttribute>();
                        output.WriteLine(string.Format("  {0,-16} {1}", commandAttribute.Name, commandAttribute.Description));
                    }
                }
                output.WriteLine();
            }

            output.WriteLine($"Run '{ProgramName} help [group] [command]' or '{ProgramName} [group] [command] --help' for more information");
        }

        private void PrintHelp(Type type, TrakHoundCommandContext context)
        {
            var output = context.Out;
            var commandGroupAttribute = type.GetCustomAttribute<CommandGroupAttribute>();
            if (commandGroupAttribute != null)
            {
                output.WriteLine($"Command Group : {commandGroupAttribute.Name}");
                if (!string.IsNullOrEmpty(commandGroupAttribute.Description)) output.WriteLine(commandGroupAttribute.Description);
                output.WriteLine();
                output.WriteLine("Commands");
                output.WriteLine("-------------------");
                output.WriteLine();

                foreach (var method in GetCommandMethods(type))
                {
                    PrintHelp(method, context);
                    output.WriteLine();
                }
            }
        }

        private void PrintHelp(MethodInfo method, TrakHoundCommandContext context)
        {
            var output = context.Out;
            var commandAttribute = method.GetCustomAttribute<CommandAttribute>();
            if (commandAttribute != null)
            {
                var groupName = method.DeclaringType.GetCustomAttribute<CommandGroupAttribute>()?.Name;
                var helpAttribute = method.GetCustomAttribute<CommandHelpAttribute>();
                var shift = "    ";

                output.WriteLine($"Command : {commandAttribute.Name}");
                if (!string.IsNullOrEmpty(commandAttribute.Description)) output.WriteLine(commandAttribute.Description);
                output.WriteLine();

                var usage = !string.IsNullOrEmpty(helpAttribute?.Usage) ? helpAttribute.Usage : GetUsage(groupName, commandAttribute.Name, method);
                output.WriteLine(shift + $"Usage : {usage}");
                if (!string.IsNullOrEmpty(helpAttribute?.Example)) output.WriteLine(shift + $"Example : {helpAttribute.Example}");
                output.WriteLine();

                var parameters = method.GetParameters().Where(o => o.ParameterType != typeof(TrakHoundCommandContext)).ToArray();
                if (parameters.Length > 0)
                {
                    output.WriteLine(shift + string.Format("{0,-30} |{1,10} |{2,10} |   {3}", "Name", "Type", "Required", "Description"));
                    output.WriteLine(shift + string.Format("{0,-30} {1,10} {2,10} {3}", new string('-', 31), new string('-', 11), new string('-', 11), "---------------"));

                    foreach (var parameter in parameters)
                    {
                        string name = null;
                        string parameterType = null;
                        string parameterDescription = null;
                        var required = parameter.HasDefaultValue ? "Optional" : "Required";

                        var commandParameterAttribute = parameter.GetCustomAttribute<CommandParameterAttribute>();
                        if (commandParameterAttribute != null)
                        {
                            name = parameter.Name;
                            parameterType = "Parameter";
                            parameterDescription = commandParameterAttribute.Description;
                        }

                        var commandOptionAttribute = parameter.GetCustomAttribute<CommandOptionAttribute>();
                        if (commandOptionAttribute != null)
                        {
                            name = $"--{parameter.Name.ToKebabCase()}";
                            if (!string.IsNullOrEmpty(commandOptionAttribute.Alias)) name += $", {commandOptionAttribute.Alias}";
                            parameterType = "Option";
                            parameterDescription = commandOptionAttribute.Description;
                        }

                        if (parameterType != null)
                        {
                            if (parameter.HasDefaultValue && parameter.DefaultValue != null) parameterDescription += $" (default: {parameter.DefaultValue})";

                            output.WriteLine(shift + string.Format("{0,-30} |{1,10} |{2,10} |   {3}", name, parameterType, required, parameterDescription));
                        }
                    }
                }
            }
        }

        private string GetUsage(string groupName, string commandName, MethodInfo method)
        {
            var parts = new List<string> { ProgramName };
            if (!string.IsNullOrEmpty(groupName)) parts.Add(groupName);
            parts.Add(commandName);

            foreach (var parameter in method.GetParameters())
            {
                if (parameter.GetCustomAttribute<CommandParameterAttribute>() != null)
                {
                    parts.Add(parameter.HasDefaultValue ? $"[{parameter.Name}]" : $"<{parameter.Name}>");
                }
            }

            if (method.GetParameters().Any(o => o.GetCustomAttribute<CommandOptionAttribute>() != null))
            {
                parts.Add("[options]");
            }

            return string.Join(' ', parts);
        }


        private class CommandMethodMatch
        {
            public MethodInfo Method { get; }
            public int ArgIndex { get; }

            public CommandMethodMatch(MethodInfo method, int argIndex)
            {
                Method = method;
                ArgIndex = argIndex;
            }
        }
    }
}
