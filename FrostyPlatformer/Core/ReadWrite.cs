#nullable enable
using System;
using System.IO;
using System.Text;
using System.Text.Json;

namespace FrostyPlatformer.Core
{
    public class ReadWrite
    {
        private static readonly JsonSerializerOptions _jsonOptions = new()
        {
            WriteIndented          = true,
            PropertyNameCaseInsensitive = true,
        };

        private readonly SafeFile _files = new();

        private string Root { get; set; }
        public string GetRoot { get { return Root; } }

        private bool EnableWriteToLog { get; set; }


        public ReadWrite(bool enableWriteToLog = false)
        {
            EnableWriteToLog = enableWriteToLog;
            Root = GetCorrectPath();
        }

        /// <summary>För tester: läser och skriver under en egen mapp.</summary>
        internal ReadWrite(string root, bool enableWriteToLog = false)
        {
            EnableWriteToLog = enableWriteToLog;
            Root = root;
        }

        /// <summary>Slår på loggen. Allt som läses och skrivs genom den här efteråt kan synas i loggfilen.</summary>
        public void EnableLog() => EnableWriteToLog = true;

        /// <summary>För tester: se <see cref="SafeFile.BeforeDiskChange"/>.</summary>
        internal Action<string>? BeforeDiskChange
        {
            get => _files.BeforeDiskChange;
            set => _files.BeforeDiskChange = value;
        }

        private string GetCorrectPath()
        {
            Root = System.IO.Path.Combine(Environment.CurrentDirectory);
            var BaseDirectory = AppDomain.CurrentDomain.BaseDirectory;
           
            return BaseDirectory;
        }


        /// <summary>
        /// Läser filen. Är den trasig, tom, låst eller borta läses reservkopian. Går inte den heller: default.
        /// </summary>
        public T? ReadJson<T>(string FilePath, string FileName, string FileExtension, bool CreateFile = true)
        {
            try
            {
                CreateIfNotExists(FilePath, FileName, FileExtension, CreateFile);
                return _files.Read(FullPathTo(FilePath, FileName, FileExtension), Parse<T>, msg => WriteToLog("ReadJson - " + msg));
            }
            catch (Exception ex)
            {
                WriteToLog(ex.ToString());
            }
            return default(T);
        }

        /// <summary>Sparar till filen. Går något fel är den gamla filen orörd och svaret false.</summary>
        /// <remarks>
        /// Används för settings.json, highscore.json och scores.json. Hur filen skyddas står i <see cref="SafeFile"/>.
        /// </remarks>
        public bool WriteJson<T>(string FilePath, string FileName, string FileExtension, T obj)
        {
            try
            {
                CreateIfNotExists(FilePath, FileName, FileExtension, CreateFile: false);   // skapar mappen
                byte[] json = new UTF8Encoding(false).GetBytes(JsonSerializer.Serialize(obj, _jsonOptions));
                _files.Write(FullPathTo(FilePath, FileName, FileExtension), json, Parse<T>);
            }
            catch (Exception ex)
            {
                WriteToLog(ex.ToString());
                return false;
            }
            return true;
        }

        private static T? Parse<T>(string json) => JsonSerializer.Deserialize<T>(json, _jsonOptions);

        public void WriteToLog(string Msg)
        {
            if (!EnableWriteToLog) return;
            try
            {
                var fullDirectory = CreateIfNotExists("\\Log", "\\log", ".txt");
                string[] lines = {
                    "--------------------------------"+DateTime.Now+"--------------------------------",
                    Msg,
                    "END"
                };

                using (StreamWriter writer = new StreamWriter(fullDirectory, true))
                {
                    foreach (var line in lines)
                        writer.WriteLine(line);
                }
            }
            catch (Exception ex) when (SafeFile.IsDiskError(ex)) { }   // en full disk får inte fälla spelet via loggen
        }

        private string FullPathTo(string FilePath, string FileName, string FileExtension)
            => NormalizeSeparators(Root + FilePath + FileName + FileExtension);

        public string CreateIfNotExists(string FilePath, string FileName, string FileExtension, bool CreateFile = true)
        {
            string PathLocation = NormalizeSeparators(Root + FilePath);
            string FullPath     = FullPathTo(FilePath, FileName, FileExtension);

            if (!string.IsNullOrEmpty(FilePath) && !System.IO.Directory.Exists(PathLocation))
            {
                var info = System.IO.Directory.CreateDirectory(PathLocation);
            }

            if (!string.IsNullOrEmpty(FilePath) && !string.IsNullOrEmpty(FileName) && !string.IsNullOrEmpty(FileExtension) && !File.Exists(FullPath))
            {
                if (CreateFile)
                {
                    using (StreamWriter writer = new StreamWriter(FullPath)) { };
                }
                else
                {
                    return string.Empty;
                }
            }

            return FullPath;
        }

        /// <summary>
        /// Normaliserar sökvägsseparatorer till plattformens egen — '\' på Windows,
        /// '/' på Linux (t.ex. Raspberry Pi).
        /// </summary>
        /// <remarks>
        /// MÖNSTER: Normaliserings-boundary (Anti-Corruption Layer för filsystemet).
        ///
        /// MOTIVERING:
        /// Kodbasens sökvägskonstanter (PathSprites, DataFile.Settings m.fl.) är skrivna
        /// med Windows-backslash. På Linux är '\' ett giltigt filnamnstecken — INTE en
        /// mappavgränsare — så utan detta blir "root/\Resources\hero.png" ETT enda knasigt
        /// filnamn och all asset-laddning brister. Genom att normalisera vid fil-I/O-gränsen
        /// (denna klass) behöver resten av koden aldrig känna till plattformen. På Windows
        /// är resultatet oförändrat (backslash → backslash), så beteendet där är intakt.
        ///
        /// ANVÄNDNING:
        /// Anropas i CreateIfNotExists på de sammansatta sökvägarna innan de rör disken.
        /// </remarks>
        internal static string NormalizeSeparators(string path)
            => path.Replace('\\', System.IO.Path.DirectorySeparatorChar)
                   .Replace('/',  System.IO.Path.DirectorySeparatorChar);


    }

}
