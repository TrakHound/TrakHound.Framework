using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace UserPackageId.Data
{
    /// <summary>
    /// Two made-up instructions, with sign-offs kept in memory, so the App runs before it's connected to anything. Replace it (see IInstructionsData)
    /// </summary>
    public class ExampleInstructionsData : IInstructionsData
    {
        private static readonly List<Instruction> _instructions = new List<Instruction>
        {
            new Instruction("bracket-op10", "BRK-2041 Mounting Bracket", "OP10 Mill", "C", new List<InstructionStep>
            {
                new InstructionStep("Check the material", "Confirm the bar stock is 6061-T6, 2 x 4 in, and matches the traveler's heat number.", null, null),
                new InstructionStep("Load the fixture", "Seat the stock against both locating pins and torque the two clamps to 40 Nm.", "Keep hands clear of the clamp jaws while torquing.", null),
                new InstructionStep("Load the program", "Load program O2041 and confirm the revision on the screen is C.", null, null),
                new InstructionStep("Touch off the tools", "Touch off T1 (face mill) and T4 (12 mm drill) and enter the offsets.", null, null),
                new InstructionStep("Run the first part", "Run the cycle with the feed override at 50% for the first part.", "Close the door before starting the cycle.", null),
                new InstructionStep("Measure the first part", "Measure the two bores (12.00 +0.02/-0 mm) and the overall height (25.4 +/-0.1 mm). Record them on the traveler.", "Stop and call quality if a dimension is out of tolerance.", null)
            }),
            new Instruction("housing-op30", "HSG-1180 Pump Housing", "OP30 Assembly", "A", new List<InstructionStep>
            {
                new InstructionStep("Inspect the housing", "Check the sealing face for scratches and burrs.", null, null),
                new InstructionStep("Press the bearing", "Press bearing 6204 into the housing until it seats against the shoulder.", "Use the press guard. Never hold the part by hand under the ram.", null),
                new InstructionStep("Fit the seal", "Lubricate the seal lip and fit it with the seal driver, spring side in.", null, null),
                new InstructionStep("Leak test", "Run the leak test at 2 bar for 30 s. The decay must be under 5 mbar.", null, null)
            })
        };

        private readonly object _lock = new object();
        private readonly List<StepSignOff> _signOffs = new List<StepSignOff>();


        public Task<IReadOnlyList<Instruction>> GetInstructions() => Task.FromResult<IReadOnlyList<Instruction>>(_instructions);

        public Task<Instruction> GetInstruction(string id) => Task.FromResult(_instructions.FirstOrDefault(o => string.Equals(o.Id, id, StringComparison.OrdinalIgnoreCase)));

        public Task SignOff(StepSignOff signOff)
        {
            lock (_lock) _signOffs.Add(signOff);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<StepSignOff>> GetSignOffs(string instructionId, DateTime since)
        {
            lock (_lock)
            {
                return Task.FromResult<IReadOnlyList<StepSignOff>>(_signOffs.Where(o => string.Equals(o.InstructionId, instructionId, StringComparison.OrdinalIgnoreCase) && o.Timestamp >= since).ToList());
            }
        }
    }
}
