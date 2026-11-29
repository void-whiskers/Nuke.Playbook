using ConsoleAppFramework;
using Nuke.Playbook.BuildTest.Buzzing;

var app = ConsoleApp.Create();

app.Add("fizzb/home/will/RiderProjects/BuildTools/src/Atom.BuildTools/Meta/PackageContents.csuzz", Commands.Play);
app.Run(args);
