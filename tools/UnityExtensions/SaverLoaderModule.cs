using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace SilkTouch.Tools
{
    public enum FileReadStatus
    {
        /// <summary>The file was read and has content.</summary>
        Ok,

        /// <summary>Neither the file nor its backup exist: nothing was ever saved there.</summary>
        Missing,

        /// <summary>Something is there but it can't be used (read error, empty file, main file gone but backup left).
        /// Callers must NOT treat this as "no data" and must not overwrite the file.</summary>
        Failed
    }

    /// <summary>
    /// Universal module for saving and loading any text information
    /// </summary>
    public static class SaverLoaderModule
    {
        #region safe (atomic) file io

        public const string BackupExtension = ".bak";
        public const string TempExtension = ".tmp";

        public static string BackupPathOf(string fullPath) => fullPath + BackupExtension;

        /// <summary>
        /// Writes <paramref name="data"/> so that <paramref name="fullPath"/> always holds either the old or the new
        /// content, never a half-written file: the data goes to "<c>path.tmp</c>" first (flushed to disk), then replaces
        /// the target in one rename. With <paramref name="keepBackup"/> the previous content is kept as "<c>path.bak</c>".
        /// Throws on failure (callers decide how to report it); the existing file is left untouched in that case.
        /// </summary>
        public static void WriteAtomic(string fullPath, string data, bool keepBackup = true)
        {
            string directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string tempPath = fullPath + TempExtension;
            using (FileStream stream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
            using (StreamWriter writer = new StreamWriter(stream, new UTF8Encoding(false)))
            {
                writer.Write(data);
                writer.Flush();
                stream.Flush(true);
            }

            if (!File.Exists(fullPath))
            {
                File.Move(tempPath, fullPath);
                return;
            }

            string backupPath = keepBackup ? BackupPathOf(fullPath) : null;
            try
            {
                File.Replace(tempPath, fullPath, backupPath, true);
            }
            catch (PlatformNotSupportedException)
            {
                // Fallback without the atomic swap: keep the backup first, so there is always a full copy somewhere.
                if (backupPath != null)
                {
                    File.Copy(fullPath, backupPath, true);
                }
                File.Delete(fullPath);
                File.Move(tempPath, fullPath);
            }
        }

        /// <summary>
        /// Reads a file written by <see cref="WriteAtomic"/> and tells "never saved" apart from "can't be read".
        /// </summary>
        public static FileReadStatus TryReadAll(string fullPath, out string data, out string error)
        {
            data = null;
            error = null;

            if (!File.Exists(fullPath))
            {
                if (File.Exists(BackupPathOf(fullPath)))
                {
                    error = $"File '{fullPath}' is missing, but its backup '{BackupPathOf(fullPath)}' exists.";
                    return FileReadStatus.Failed;
                }
                return FileReadStatus.Missing;
            }

            try
            {
                data = File.ReadAllText(fullPath, Encoding.UTF8);
            }
            catch (Exception e)
            {
                error = $"Can't read '{fullPath}': {e.Message}";
                return FileReadStatus.Failed;
            }

            if (string.IsNullOrWhiteSpace(data))
            {
                error = $"File '{fullPath}' is empty.";
                return FileReadStatus.Failed;
            }

            return FileReadStatus.Ok;
        }

        #endregion safe (atomic) file io

        #region for window saves in application folder

        //uncomment line below
        //public static string StandartSavesPath => Application.dataPath.Substring(0, Application.dataPath.LastIndexOf("/")) + "/Standart_Saves";

        #endregion for window saves in application folder

        #region for universal saves

        public static string StandardSavesPath => Application.persistentDataPath + "/Standart_Saves";

        #endregion for universal saves

        #region public functions

        /// <summary>
        /// Saves data to a file with the specified name. Remember that this function saves the file in a standard folder.
        /// </summary>
        /// <param name="fileName">Name of file</param>
        /// <param name="stringData">Your string data</param>
        public static void SaveMyDataToFile(string fileName, string stringData)
        {
            try
            {
                fileName = Normalizer(fileName);
                OverGeneratePath(StandardSavesPath + fileName);
                FileStream fileStream = new FileStream(StandardSavesPath + fileName, FileMode.Create);
                StreamWriter myFile = new StreamWriter(fileStream);
                myFile.Write(stringData);
                myFile.Close();
            }
            catch (Exception e)
            {
                Debug.Log(e);
            }
        }

        /// <summary>
        /// Load string data from file. Remember that this function loads the file from the standard folder.
        /// </summary>
        /// <param name="fileName">Name of file</param>
        /// <returns>String data or "", if file don`t exist</returns>
        public static string LoadMyDataFromFile(string fileName)
        {
            try
            {
                fileName = Normalizer(fileName);
                if (File.Exists(StandardSavesPath + fileName))
                {
                    StreamReader myFile = new StreamReader(StandardSavesPath + fileName);
                    string DString = myFile.ReadToEnd();
                    myFile.Close();
                    return DString;
                }
            }
            catch (Exception e)
            {
                Debug.Log(e);
            }

            return "";
        }

        /// <summary>
        /// Saves data to a file with the specified name. Remember that in this function you must specify the full path to the file.
        /// </summary>
        /// <param name="fullPath">Full path to file</param>
        /// <param name="stringData">Your string data</param>
        public static void SaveMyDataTo(string fullPath, string stringData)
        {
            try
            {
                OverGeneratePath(fullPath);
                FileStream fileStream = new FileStream(fullPath, FileMode.Create);
                StreamWriter MyFile = new StreamWriter(fileStream);
                MyFile.Write(stringData);
                MyFile.Close();
            }
            catch (Exception e)
            {
                Debug.Log(e);
            }
        }

        /// <summary>
        /// Load string data from file. Remember that in this function you must specify the full path to the file.
        /// </summary>
        /// <param name="fullPath">Full path to file</param>
        /// <returns>String data or "", if file don`t exist</returns>
        public static string LoadMyDataFrom(string fullPath)
        {
            try
            {
                if (File.Exists(fullPath))
                {
                    StreamReader MyFile = new StreamReader(fullPath);
                    string DString = MyFile.ReadToEnd();
                    MyFile.Close();
                    return DString;
                }
            }
            catch (Exception e)
            {
                Debug.Log(e);
            }

            return "";
        }

        public static string OverGeneratePath(string fileName)
        {
            List<string> finalListOfPathParts = NormalizePath(fileName);

            string returnedPath = "";
            for (int i = 0; i < finalListOfPathParts.Count - 1; i++)
            {
                returnedPath += finalListOfPathParts[i] + "/";
                if (!Directory.Exists(returnedPath))
                {
                    try
                    {
                        Directory.CreateDirectory(returnedPath);
                    }
                    catch (Exception e)
                    {
                        Debug.LogError(e);
                    }
                }
            }

            returnedPath += finalListOfPathParts[finalListOfPathParts.Count - 1];
            return returnedPath;
        }

        private static List<string> NormalizePath(string fileName)
        {
            string[] tempArray = fileName.Split('/');
            return tempArray.Where(t => t != "").ToList();
        }

        #endregion public functions

        #region private functions

        private static string Normalizer(string fileName)
        {
            if (fileName.IndexOf('/') == 0)
            {
                return fileName;
            }
            else
            {
                return "/" + fileName;
            }
        }

        #endregion private functions
    }

}