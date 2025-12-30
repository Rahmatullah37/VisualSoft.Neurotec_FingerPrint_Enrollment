using Neurotec.Biometrics;
using Neurotec.Biometrics.Client;
using Neurotec.Images;
using Neurotec.IO;
using Neurotec.Licensing;


namespace BiometricConsoleApp
{
    class Program
    {


        static async Task Main(string[] args)
        {
            SetupNativeDllPaths();

            if (!InitializeLicenses())
            {
                Console.WriteLine("\nFailed to initialize licenses. Press any key to exit...");
                Console.ReadKey();
                return;
            }

            BiometricService biometricService = null;
            try
            {
                Console.WriteLine("Connecting to Remote Cluster Server...");
                biometricService = await BiometricService.CreateWithRemoteClusterAsync(
                    serverAddress: "192.168.18.142",
                    clientPort: 25452,
                    adminPort: 24932
                );
                Console.WriteLine("Connected to remote cluster.\n");
            }
            catch (Exception ex)
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"\n Failed to connect to remote cluster server: {ex.Message}");
                Console.ResetColor();
                return;
            }

            using (biometricService)
            {
                bool running = true;
                while (running)
                {
                    Console.WriteLine("\nChoose an operation:");
                    Console.WriteLine("1. Identify (1:N)");
                    Console.WriteLine("2. Enroll (Add subject to remote database)");
                    Console.WriteLine("3. Exit");
                    Console.Write("Selection: ");
                    var sel = Console.ReadLine()?.Trim();

                    switch (sel)
                    {
                        case "1":
                            Console.Write("\nEnter fingerprint image path (or 'back' to menu): ");
                            var idPath = Console.ReadLine()?.Trim('"');
                            if (string.IsNullOrWhiteSpace(idPath) || idPath.Equals("back", StringComparison.OrdinalIgnoreCase)) break;
                            await PerformIdentification(biometricService, idPath);
                            break;

                        case "2":
                            Console.WriteLine("\nEnrollment Options:");
                            Console.WriteLine("1. Enroll single WSQ file");
                            Console.WriteLine("2. Enroll from CSV file (batch)");
                            Console.Write("Select option: ");
                            var esel = Console.ReadLine()?.Trim();

                            if (esel == "1")
                            {
                                Console.Write("\nEnter WSQ image path: ");
                                string file = Console.ReadLine()?.Trim('"');
                                await PerformEnrollment(biometricService, file);
                            }
                            else if (esel == "2")
                            {
                                Console.Write("\nEnter CSV file path: ");
                                string csv = Console.ReadLine()?.Trim('"');
                                await PerformEnrollmentFromCsv(biometricService, csv);
                            }
                            else
                            {
                                Console.WriteLine("Invalid option.");
                            }
                            break;


                        case "3":
                            running = false;
                            Console.WriteLine("Exiting...");
                            break;

                        default:
                            Console.WriteLine("Invalid selection.");
                            break;
                    }
                }
            }
        }

        // --- PerformIdentification method ---
        static async Task PerformIdentification(BiometricService service, string filePath)
        {
            if (!File.Exists(filePath))
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"\nFile not found: {filePath}");
                Console.ResetColor();
                return;
            }

            string extension = Path.GetExtension(filePath).ToLower();
            string[] supportedFormats = { ".wsq" };
            if (!Array.Exists(supportedFormats, ext => ext == extension))
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"\n Unsupported file format: {extension}");
                Console.ResetColor();
                return;
            }

            NSubject subject = null;
            try
            {
                Console.WriteLine("\n Processing image...");
                subject = new NSubject();
                var finger = new NFinger
                {
                    Image = NImage.FromFile(filePath),
                    Position = NFPosition.RightIndex,
                    ImpressionType = NFImpressionType.NonliveScanPlain
                };
                subject.Fingers.Add(finger);


                var result = await service.IdentifyWithSubjectAsync(subject);

                // print results
                Console.WriteLine("\n" + new string('-', 50));
                Console.WriteLine("Identification Result:");
                Console.WriteLine(new string('-', 50));

                if (result.Success && !string.IsNullOrEmpty(result.MatchedSubjectId))
                {
                    Console.ForegroundColor = ConsoleColor.Green;
                    Console.WriteLine("Status: MATCH FOUND");
                    Console.WriteLine($"Matched Subject:    {result.MatchedSubjectId}");
                    Console.WriteLine($"Matching Score:     {result.MatchingScore}");
                }
                else
                {
                    Console.ForegroundColor = ConsoleColor.Red;
                    Console.WriteLine("Status: NO MATCH");
                }

                Console.ResetColor();
                Console.WriteLine($"Threshold:          {result.MatchingThreshold}");
                Console.WriteLine($"Biometric Status:   {result.Status}");
                Console.WriteLine($"Message:            {result.Message}");

                if (result.AllMatches != null && result.AllMatches.Count > 0)
                {
                    Console.WriteLine($"\nAll Matches Found: {result.AllMatches.Count}");
                    Console.WriteLine(new string('-', 50));
                    for (int i = 0; i < Math.Min(10, result.AllMatches.Count); i++)
                    {
                        var match = result.AllMatches[i];
                        Console.WriteLine($"  {i + 1}. ID: {match.SubjectId,-15} Score: {match.Score}");
                    }
                    if (result.AllMatches.Count > 10)
                    {
                        Console.WriteLine($"  ... and {result.AllMatches.Count - 10} more matches");
                    }
                }
            }
            catch (Exception ex)
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"\n Error: {ex.Message}");
                if (ex.InnerException != null)
                    Console.WriteLine($"   Inner Error: {ex.InnerException.Message}");
                Console.ResetColor();
            }
            finally
            {
                subject?.Dispose();  // ← ADD THIS!
            }
        }
        // --- PerformEnrollment method ---
        static async Task PerformEnrollment(BiometricService service, string filePath)
        {
            if (!File.Exists(filePath))
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"\nFile not found: {filePath}");
                Console.ResetColor();
                return;
            }

            // ask for Subject ID
            Console.Write("Enter Subject ID to enroll (alphanumeric only): ");
            string subjectId = Console.ReadLine()?.Trim();
            if (string.IsNullOrWhiteSpace(subjectId))
            {
                Console.WriteLine("Invalid Subject ID. Enrollment cancelled.");
                return;
            }

            try
            {
                Console.WriteLine("\n Preparing image for enrollment...");
                var subject = new NSubject();
                subject.Id = subjectId; // set subject id before enroll
                var finger = new NFinger
                {
                    Image = NImage.FromFile(filePath),
                    Position = NFPosition.RightIndex,
                    ImpressionType = NFImpressionType.NonliveScanPlain
                };
                subject.Fingers.Add(finger);

                // This line now works because BiometricService has EnrollWithSubjectAsync
                var result = await service.EnrollWithSubjectAsync(subject);

                Console.WriteLine("\n" + new string('-', 50));
                Console.WriteLine("Enrollment Result:");
                Console.WriteLine(new string('-', 50));
                Console.WriteLine($"Status: {result.Status}");
                Console.WriteLine($"Message: {result.Message}");

                if (result.Success)
                {
                    Console.ForegroundColor = ConsoleColor.Green;
                    Console.WriteLine($"Enrollment succeeded. Subject ID: {subjectId}");
                    Console.ResetColor();
                }
                else
                {
                    Console.ForegroundColor = ConsoleColor.Yellow;
                    Console.WriteLine("Enrollment failed.");
                    Console.ResetColor();
                }
            }
            catch (Exception ex)
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"\n Enrollment Error: {ex.Message}");
                if (ex.InnerException != null) Console.WriteLine($" Inner: {ex.InnerException.Message}");
                Console.ResetColor();
            }
        }


        // --- PerformEnrollment from csv file method ---
        //static async Task PerformEnrollmentFromCsv(BiometricService service, string csvPath)
        //{
        //    if (!File.Exists(csvPath))
        //    {
        //        Console.ForegroundColor = ConsoleColor.Red;
        //        Console.WriteLine($"\nCSV file not found: {csvPath}");
        //        Console.ResetColor();
        //        return;
        //    }

        //    const string basePath = @"F:\Neurotec Biometric 2025\";
        //    // Target folders you want to process
        //    string[] targetFolders = { "221" };

        //    int totalSuccess = 0, totalDuplicate = 0, totalFailed = 0;

        //    var lines = File.ReadAllLines(csvPath).Skip(1); // skip header

        //    foreach (var folderId in targetFolders)
        //    {
        //        int success = 0, duplicate = 0, failed = 0;

        //        // Filter CSV rows for this folder
        //        var folderLines = lines.Where(line => line.Contains($"Fingerprints\\{folderId}\\")).ToList();

        //        if (folderLines.Count == 0)
        //        {
        //            Console.WriteLine($"No records found for folder {folderId} in CSV.");
        //            continue;
        //        }

        //        int counter = 1;

        //        foreach (var line in folderLines)
        //        {
        //            try
        //            {
        //                var columns = line.Split(',');
        //                string folderRelativePath = columns.FirstOrDefault(c => c.Contains("Fingerprints"));

        //                if (string.IsNullOrEmpty(folderRelativePath))
        //                {
        //                    failed++;
        //                    continue;
        //                }

        //                // Full folder path
        //                string fullFolder = Path.Combine(basePath, folderRelativePath);

        //                if (!Directory.Exists(fullFolder))
        //                {
        //                    Console.WriteLine($"Folder not found: {fullFolder}");
        //                    failed++;
        //                    continue;
        //                }

        //                // Get all WSQ files inside this folder
        //                var wsqFiles = Directory.GetFiles(fullFolder, "*.wsq");

        //                if (wsqFiles.Length == 0)
        //                {
        //                    Console.WriteLine($"No WSQ files found in: {fullFolder}");
        //                    failed++;
        //                    continue;
        //                }

        //                foreach (var wsqFullPath in wsqFiles)
        //                {
        //                    string subjectId = $"{folderId}_{counter}";
        //                    var subject = new NSubject { Id = subjectId };

        //                    var finger = new NFinger
        //                    {
        //                        Image = NImage.FromFile(wsqFullPath),
        //                        Position = NFPosition.Unknown,
        //                        ImpressionType = NFImpressionType.NonliveScanPlain
        //                    };

        //                    subject.Fingers.Add(finger);

        //                    var result = await service.EnrollWithSubjectAsync(subject);

        //                    if (result.Success)
        //                    {
        //                        Console.ForegroundColor = ConsoleColor.Green;
        //                        Console.WriteLine($"[ENROLLED] {subjectId}");
        //                        success++;
        //                    }
        //                    else if (result.Status.Contains("Duplicate"))
        //                    {
        //                        Console.ForegroundColor = ConsoleColor.Yellow;
        //                        Console.WriteLine($"[DUPLICATE] {subjectId}");
        //                        duplicate++;
        //                    }
        //                    else
        //                    {
        //                        Console.ForegroundColor = ConsoleColor.Red;
        //                        Console.WriteLine($"[FAILED] {subjectId} - {result.Message}");
        //                        failed++;
        //                    }

        //                    Console.ResetColor();
        //                    counter++;
        //                }
        //            }
        //            catch
        //            {
        //                failed++;
        //            }
        //        }

        //        Console.WriteLine($"\nFolder {folderId} Summary:");
        //        Console.WriteLine($"  SUCCESS : {success}");
        //        Console.WriteLine($"  DUPLICATE: {duplicate}");
        //        Console.WriteLine($"  FAILED  : {failed}");

        //        totalSuccess += success;
        //        totalDuplicate += duplicate;
        //        totalFailed += failed;

        //        Console.Write("\nContinue to next folder? (y/n): ");
        //        string cont = Console.ReadLine()?.Trim().ToLower();
        //        if (cont != "y") break;
        //    }

        //    // Final overall summary
        //    Console.WriteLine("\n----------------------------------");
        //    Console.WriteLine("Overall Enrollment Summary");
        //    Console.WriteLine("----------------------------------");
        //    Console.ForegroundColor = ConsoleColor.Green;
        //    Console.WriteLine($"TOTAL SUCCESS  : {totalSuccess}");
        //    Console.ForegroundColor = ConsoleColor.Yellow;
        //    Console.WriteLine($"TOTAL DUPLICATE: {totalDuplicate}");
        //    Console.ForegroundColor = ConsoleColor.Red;
        //    Console.WriteLine($"TOTAL FAILED   : {totalFailed}");
        //    Console.ResetColor();

        //}


        // ---- Keep your SetupNativeDllPaths() and InitializeLicenses() methods as before ----

        static async Task PerformEnrollmentFromCsv(BiometricService service, string csvPath)
        {
            if (!File.Exists(csvPath))
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"\nCSV file not found: {csvPath}");
                Console.ResetColor();
                return;
            }

            const string basePath = @"F:\Neurotec Biometric 2025\";
            string[] targetFolders = { "221" };

            int totalSuccess = 0, totalDuplicate = 0, totalFailed = 0;

            var lines = File.ReadAllLines(csvPath).Skip(1); // skip header

            foreach (var folderId in targetFolders)
            {
                int success = 0, duplicate = 0, failed = 0;

                var folderLines = lines.Where(line => line.Contains($"Fingerprints\\{folderId}\\")).ToList();

                if (folderLines.Count == 0)
                {
                    Console.WriteLine($"No records found for folder {folderId} in CSV.");
                    continue;
                }

                int counter = 1;

                foreach (var line in folderLines)
                {
                    try
                    {
                        var columns = line.Split(',');
                        string folderRelativePath = columns.FirstOrDefault(c => c.Contains("Fingerprints"));

                        if (string.IsNullOrEmpty(folderRelativePath))
                        {
                            failed++;
                            continue;
                        }

                        string fullFolder = Path.Combine(basePath, folderRelativePath);

                        if (!Directory.Exists(fullFolder))
                        {
                            Console.WriteLine($"Folder not found: {fullFolder}");
                            failed++;
                            continue;
                        }

                        var wsqFiles = Directory.GetFiles(fullFolder, "*.wsq");

                        if (wsqFiles.Length == 0)
                        {
                            Console.WriteLine($"No WSQ files found (after ignoring cro_fp_photo.wsq) in: {fullFolder}");
                            failed++;
                            continue;
                        }

                        foreach (var wsqFullPath in wsqFiles)
                        {
                            string fileName = Path.GetFileName(wsqFullPath);
                            if (fileName.Equals("cro_fp_photo.wsq", StringComparison.OrdinalIgnoreCase))
                            {
                                Console.ForegroundColor = ConsoleColor.Cyan;
                                Console.WriteLine($"[SKIPPED] {fileName}");
                                Console.ResetColor();
                                continue; // skip this file
                            }

                            string subjectId = $"{folderId}_{counter}";
                            var subject = new NSubject { Id = subjectId };

                            var finger = new NFinger
                            {
                                Image = NImage.FromFile(wsqFullPath),
                                Position = NFPosition.Unknown,
                                ImpressionType = NFImpressionType.NonliveScanPlain
                            };

                            subject.Fingers.Add(finger);

                            var sw = System.Diagnostics.Stopwatch.StartNew(); // Start timing
                            var result = await service.EnrollWithSubjectAsync(subject);
                            sw.Stop(); // Stop timing

                            if (result.Success)
                            {
                                Console.ForegroundColor = ConsoleColor.Green;
                                Console.WriteLine($"[ENROLLED] {subjectId} - Time: {sw.ElapsedMilliseconds} ms");
                                success++;
                            }
                            else if (result.Status.Contains("Duplicate"))
                            {
                                Console.ForegroundColor = ConsoleColor.Yellow;
                                Console.WriteLine($"[DUPLICATE] {subjectId} - Time: {sw.ElapsedMilliseconds} ms");
                                duplicate++;
                            }
                            else
                            {
                                Console.ForegroundColor = ConsoleColor.Red;
                                Console.WriteLine($"[FAILED] {subjectId} - {result.Message} - Time: {sw.ElapsedMilliseconds} ms");
                                failed++;
                            }

                            Console.ResetColor();
                            counter++;
                        }
                    }
                    catch
                    {
                        failed++;
                    }
                }

                Console.WriteLine($"\nFolder {folderId} Summary:");
                Console.WriteLine($"  SUCCESS : {success}");
                Console.WriteLine($"  DUPLICATE: {duplicate}");
                Console.WriteLine($"  FAILED  : {failed}");

                totalSuccess += success;
                totalDuplicate += duplicate;
                totalFailed += failed;

                Console.Write("\nContinue to next folder? (y/n): ");
                string cont = Console.ReadLine()?.Trim().ToLower();
                if (cont != "y") break;
            }

            Console.WriteLine("\n----------------------------------");
            Console.WriteLine("Overall Enrollment Summary");
            Console.WriteLine("----------------------------------");
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine($"TOTAL SUCCESS  : {totalSuccess}");
            Console.ForegroundColor = ConsoleColor.Yellow;
            Console.WriteLine($"TOTAL DUPLICATE: {totalDuplicate}");
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"TOTAL FAILED   : {totalFailed}");
            Console.ResetColor();
        }

        private static void SetupNativeDllPaths()
        {
            string baseDir = AppContext.BaseDirectory;
            Environment.SetEnvironmentVariable("PATH", baseDir + ";" + Environment.GetEnvironmentVariable("PATH"));
        }

        private static bool InitializeLicenses()
        {
            const string Address = "192.168.18.142";
            const string Port = "5000";

            string[] licenses =
            {
                "Biometrics.FingerExtraction",
                "Biometrics.FingerMatchingFast",
                "Biometrics.FingerMatching",
                "Biometrics.FingerQualityAssessment",
                "Biometrics.Standards.Fingers",
                "Biometrics.Standards.FingerTemplates",
                "Images.WSQ"
            };

            Console.WriteLine("Obtaining Neurotec licenses...");
            try
            {
                foreach (string license in licenses)
                {
                    if (!NLicense.ObtainComponents(Address, Port, license))
                    {
                        throw new Exception($"Failed to obtain: {license}");
                    }
                }
                Console.WriteLine("All licenses obtained\n");
                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"License error: {ex.Message}");
                return false;
            }
        }


        // --- BiometricService additions ---
        public class BiometricService : IDisposable
        {
            private readonly NBiometricClient _client;

            private BiometricService(NBiometricClient client)
            {
                _client = client;
            }

            // --------------------------------------------------------
            // CREATE REMOTE CLUSTER BIOMETRIC CLIENT
            // --------------------------------------------------------
            public static async Task<BiometricService> CreateWithRemoteClusterAsync(string serverAddress, int clientPort, int adminPort)
            {

                var client = new NBiometricClient
                {
                    UseDeviceManager = false,
                    BiometricTypes = NBiometricType.Finger,
                    MatchingThreshold = 48,
                    FingersFastExtraction = true,
                    FingersReturnBinarizedImage = true,
                    FingersCalculateNfiq = true
                };

                client.RemoteConnections.Clear();
                client.RemoteConnections.Add(new NClusterBiometricConnection(
                    serverAddress, clientPort, adminPort));
                Console.WriteLine($"Going to initialize NBiometricClient: {serverAddress}:{clientPort}:{adminPort}");
                await client.InitializeAsync();

                //client.LocalOperations = NBiometricOperations.None;
                //NBiometricOperations LocalOperations = NBiometricOperations.None;

                client.LocalOperations = NBiometricOperations.CreateTemplate
                             | NBiometricOperations.Detect
                             | NBiometricOperations.DetectSegments
                             | NBiometricOperations.Segment
                             | NBiometricOperations.AssessQuality;




                return new BiometricService(client);
            }

            // --------------------------------------------------------
            // 1:N IDENTIFICATION 
            // --------------------------------------------------------
            public async Task<IdentificationResult> IdentifyWithSubjectAsync(NSubject subject)
            {
                try
                {
                    Console.WriteLine("Performing template extraction...");

                    Console.WriteLine("=== Subject Debug Info ===");
                    Console.WriteLine($"Fingers count: {subject.Fingers.Count}");
                    foreach (var finger in subject.Fingers)
                    {
                        Console.WriteLine($"Finger Position: {finger.Position}");
                        Console.WriteLine($"Image null: {finger.Image}");
                        Console.WriteLine($"File name: {finger.FileName}");
                    }
                    // Validate subject
                    if (subject == null || subject.Fingers.Count == 0)
                    {
                        return new IdentificationResult
                        {
                            Success = false,
                            Status = "InvalidInput",
                            Message = "Subject is null or has no fingers",
                            AllMatches = new List<MatchResult>()
                        };
                    }

                    var extractTask = _client.CreateTask(NBiometricOperations.CreateTemplate, subject);
                    extractTask = await _client.PerformTaskAsync(extractTask);

                    Console.WriteLine($"Extract status: {extractTask.Status}");
                    if (extractTask.Error != null)
                    {
                        Console.WriteLine($"Extraction error: {extractTask.Error}");
                    }

                    if (extractTask.Status != NBiometricStatus.Ok)
                    {
                        Console.WriteLine($"Template extraction failed with status: {extractTask.Status}");
                        return new IdentificationResult
                        {
                            Success = false,
                            Status = extractTask.Status.ToString(),
                            Message = $"Template extraction failed: {extractTask.Status}",
                            AllMatches = new List<MatchResult>()
                        };
                    }

                    Console.WriteLine("Template OK -> Sending to cluster for IDENTIFICATION");

                    var identifyTask = _client.CreateTask(NBiometricOperations.Identify, subject);
                    identifyTask = await _client.PerformTaskAsync(identifyTask);

                    var result = new IdentificationResult
                    {
                        Success = identifyTask.Status == NBiometricStatus.Ok,
                        Status = identifyTask.Status.ToString(),
                        MatchingThreshold = _client.MatchingThreshold,
                        Message = identifyTask.Status == NBiometricStatus.Ok
                            ? "Identification completed successfully"
                            : $"Identification failed: {identifyTask.Status}"
                    };

                    if (subject.MatchingResults != null && subject.MatchingResults.Count > 0)
                    {
                        var best = subject.MatchingResults[0];
                        result.MatchedSubjectId = best.Id;
                        result.MatchingScore = best.Score;
                        result.AllMatches = subject.MatchingResults
                            .Select(m => new MatchResult { SubjectId = m.Id, Score = m.Score })
                            .ToList();
                    }
                    else
                    {
                        result.AllMatches = new List<MatchResult>();
                    }

                    return result;
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"ERROR during identification: {ex.Message}");
                    return new IdentificationResult
                    {
                        Success = false,
                        Status = "Error",
                        Message = $"Error: {ex.Message}",
                        AllMatches = new List<MatchResult>()
                    };
                }
                // NO FINALLY - caller disposes the subject
            }

            // --------------------------------------------------------
            // ENROLL SUBJECT IN REMOTE CLUSTER 
            // --------------------------------------------------------
            public async Task<EnrollmentResult> EnrollWithSubjectAsync(NSubject subject)
            {
                try
                {
                    // Ensure the subject ID is set before proceeding
                    if (string.IsNullOrEmpty(subject.Id))
                    {
                        return new EnrollmentResult
                        {
                            Success = false,
                            Status = NBiometricStatus.InternalError.ToString(),
                            Message = "Subject ID must be set on the NSubject before enrollment."
                        };
                    }

                    // Extract template first (Local operation)
                    var extractTask = _client.CreateTask(NBiometricOperations.CreateTemplate, subject);
                    extractTask = await _client.PerformTaskAsync(extractTask);

                    if (extractTask.Status != NBiometricStatus.Ok)
                    {
                        return new EnrollmentResult
                        {
                            Success = false,
                            Status = extractTask.Status.ToString(),
                            Message = $"Template extraction failed: {extractTask.Status}"
                        };
                    }

                    // Send to cluster for Enrollment (Remote operation)
                    var enrollTask = _client.CreateTask(NBiometricOperations.Enroll, subject);
                    enrollTask = await _client.PerformTaskAsync(enrollTask);

                    return new EnrollmentResult
                    {
                        Success = enrollTask.Status == NBiometricStatus.Ok,
                        Status = enrollTask.Status.ToString(),
                        Message = enrollTask.Status == NBiometricStatus.Ok ? "Subject enrolled successfully." : $"Enrollment failed: {enrollTask.Status}"
                    };
                }
                finally
                {
                    subject?.Dispose();
                }
            }

            public void Dispose()
            {
                _client?.Dispose();
            }
        }

        // ---- small DTOs ----
        public class IdentificationResult
        {
            public bool Success { get; set; }
            public string Status { get; set; }
            public string MatchedSubjectId { get; set; }
            public int MatchingScore { get; set; }
            public int MatchingThreshold { get; set; }
            public string Message { get; set; }
            public List<MatchResult> AllMatches { get; set; }
        }

        public class MatchResult
        {
            public string SubjectId { get; set; }
            public int Score { get; set; }
        }

        // ---- NEW DTO for Enrollment Result ----
        public class EnrollmentResult
        {
            public bool Success { get; set; }
            public string Status { get; set; }
            public string Message { get; set; }
        }
    }
}