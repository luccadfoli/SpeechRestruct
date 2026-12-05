using System;
using System.IO;
using System.Threading;
using System.Web.Script.Serialization;

namespace SpeechRestruct
{
    internal static class FormatterTests
    {
        private static void Check(bool value, string name)
        {
            if (!value) throw new InvalidOperationException(name);
            Console.WriteLine("PASS " + name);
        }

        public static int Main(string[] args)
        {
            Check(!LocalFormatter.PreservesWords("Use account_id.", "Use account__id."), "identifier integrity");
            Check(LocalFormatter.PreservesWords("It uses thirty six volts.", "It uses 36 V."), "number and unit equivalence");
            Check(!LocalFormatter.PreservesWords("It uses thirty six volts.", "It uses 63 V."), "changed amount rejected");
            Check(!LocalFormatter.PreservesWords("Do not send it.", "Do send it."), "negation retained");
            Check(!LocalFormatter.PreservesWords("The offset is -3.2.", "The offset is 3.2."), "numeric sign retained");
            Check(EditingPlan.SplitNotes("Say \"next note\" aloud.").Length == 1, "quoted formatting word protected");
            Check(LocalFormatter.PreservesWords("i dont know", "I don't know."), "apostrophe repair");
            Check(EditingPlan.Layout("Open the gate. Check the lights.",
                "[{\"kind\":\"bullet\",\"text\":\"Open the gate.\"},{\"kind\":\"bullet\",\"text\":\"Check the lights.\"}]") ==
                "- Open the gate." + Environment.NewLine + "- Check the lights.", "layout renders source spans");
            Check(EditingPlan.Layout("Open the gate. Check the lights.",
                "[{\"kind\":\"bullet\",\"text\":\"Check the lights.\"}]") == null, "layout cannot drop words");
            var serializer = new JavaScriptSerializer();
            var plan = serializer.Serialize(new[] { new { before = "green folders, sorry, blue folders", after = "blue folders" } });
            Check(EditingPlan.ApplyCorrections("Bring green folders, sorry, blue folders today.", plan) == "Bring blue folders today.", "targeted correction");
            Check(EditingPlan.ApplyCorrections("She said, \"green folders, sorry, blue folders\".", plan) ==
                "She said, \"green folders, sorry, blue folders\".", "quoted correction protected");
            Check(EditingPlan.ApplyCorrections("Bring green folders today.", plan) == "Bring green folders today.", "invented source rejected");
            Check(EditingPlan.ApplyCorrections("Keep it.", "invalid json") == "Keep it.", "malformed plan recovery");
            Check(EditingPlan.ResolveValueCorrections("Arrive Wednesday, no, Friday.") == "Arrive Friday.", "explicit day replacement");
            Check(EditingPlan.ResolveValueCorrections("She said \"Wednesday no Friday\".") == "She said \"Wednesday no Friday\".", "quoted day protected");

            // Development cases are written independently of the supplied benchmark.
            var samples = new[] {
                "Please order green folders, sorry, blue folders for reception.",
                "The courier should arrive Thursday no Friday before lunch.",
                "Drop it at reception, actually leave it with the caretaker.",
                "For the workshop, check the projector, print the handouts and unlock the side door.",
                "I walked to reception and waited until the caretaker arrived.",
                "The motor needs thirty six volts. Next note the package arrives tomorrow.",
                "Send the archive to Renata, not to Roberto.",
                "The setting is max_retry_count and the file is worker.json.",
                "What happens if the router loses power?",
                "um hmm uh"
            };
            var profile = args.Length == 1 ? FormatterProfile.Create(3, "", args[0]) : FormatterProfile.Create(0, null, null);
            using (var session = new LocalFormatter.ModelSession(profile))
            using (var output = new StreamWriter("development-results.jsonl"))
            {
                foreach (string input in samples)
                {
                    var result = LocalFormatter.FormatLong(input, 2, CancellationToken.None, profile, session: session);
                    Console.WriteLine(input + " => " + result.Replace(Environment.NewLine, " | "));
                    output.WriteLine(serializer.Serialize(new { input = input, output = result }));
                    Check(EditingPlan.PreservesLiterals(input, result), "model preserves literal identifiers");
                    if (input == samples[3]) Check(result.Contains("- "), "model recognizes list");
                    if (input == samples[0]) Check(!result.Contains("green") && result.Contains("blue"), "model applies noun correction");
                    if (input == samples[1]) Check(!result.Contains("Thursday") && result.Contains("Friday"), "day correction");
                    if (input == samples[2]) Check(!result.Contains("reception") && result.Contains("caretaker"), "model applies action correction");
                    if (input == samples[4]) Check(!result.Contains("- "), "narrative remains prose");
                    if (input == samples[5]) Check(result.Contains(Environment.NewLine + Environment.NewLine), "notes separated");
                    if (input == samples[9]) Check(result.Length == 0, "filler only is empty");
                }
            }
            return 0;
        }
    }
}
