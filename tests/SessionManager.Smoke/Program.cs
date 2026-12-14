using SessionManager.Smoke;

if (args.Length != 1)
{
    Console.Error.WriteLine("Usage: SessionManager.Smoke <path to samples/conversations.json>");
    return 2;
}

SiteUrlChecks.Run();
SampleChecks.Run(args[0]);
ParserChecks.Run();
ImportChecks.Run();
StoreChecks.Run(args[0]);
FilterChecks.Run(args[0]);
ReviewChecks.Run(args[0]);
CsvChecks.Run();
ListChecks.Run(args[0]);
MarkChecks.Run(args[0]);
BulkDeleteChecks.Run();
return Test.Finish();
