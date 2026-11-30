using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace UserPackageId.Data
{
    /// <summary>
    /// Where the App gets its work instructions and keeps the step sign-offs. ExampleInstructionsData has two made-up instructions and
    /// keeps sign-offs in memory (lost when the App restarts): replace it with a class that reads the instructions and saves the
    /// sign-offs through the page's Client (ex. instructions as JSON in Client.Services.Blobs, sign-offs in Client.Services.Tables),
    /// and create that in InstructionsDataSource
    /// </summary>
    public interface IInstructionsData
    {
        Task<IReadOnlyList<Instruction>> GetInstructions();

        Task<Instruction> GetInstruction(string id);

        Task SignOff(StepSignOff signOff);

        /// <summary>
        /// An instruction's sign-offs since a time, oldest first
        /// </summary>
        Task<IReadOnlyList<StepSignOff>> GetSignOffs(string instructionId, DateTime since);
    }

    public static class InstructionsDataSource
    {
        public static IInstructionsData Instance { get; } = new ExampleInstructionsData();
    }

    public record Instruction(string Id, string Part, string Operation, string Revision, IReadOnlyList<InstructionStep> Steps);

    /// <param name="Caution">A safety or quality warning shown with the step (null for none)</param>
    /// <param name="ImagePath">An image in the App's wwwroot (ex. images/fixture.jpg), or null</param>
    public record InstructionStep(string Title, string Detail, string Caution, string ImagePath);

    /// <param name="Step">The step's number, from 1</param>
    public record StepSignOff(string InstructionId, string Revision, int Step, string Operator, DateTime Timestamp);
}
