using System;
using System.Collections.Generic;
using System.IO;

namespace AnimeGamesLauncher.Core
{
    public enum MovePhase
    {
        Preparing,
        Copying,
        Verifying,
        Finalizing,
        Done,
        Cancelled
    }

    public sealed class FolderStats
    {
        public long TotalBytes { get; set; }
        public int FileCount { get; set; }
        public int DirectoryCount { get; set; }
    }

    public sealed class DriveEntry
    {
        public string Name { get; set; }
        public string RootPath { get; set; }
        public string VolumeLabel { get; set; }
        public string FileSystem { get; set; }
        public DriveType DriveType { get; set; }
        public string TypeLabel { get; set; }
        public long TotalBytes { get; set; }
        public long FreeBytes { get; set; }
        public double FreePercent { get; set; }
        public double UsedPercent { get; set; }

        public bool IsFixed { get { return DriveType == DriveType.Fixed; } }
        public bool IsRemovable { get { return DriveType == DriveType.Removable; } }
        public bool IsNetwork { get { return DriveType == DriveType.Network; } }
    }

    public sealed class MoveProgress
    {
        public MovePhase Phase { get; set; }
        public double Percent { get; set; }
        public long CopiedBytes { get; set; }
        public long TotalBytes { get; set; }
        public int FilesCopied { get; set; }
        public int TotalFiles { get; set; }
        public double BytesPerSecond { get; set; }
        public TimeSpan? Eta { get; set; }
        public string Message { get; set; }
    }

    public sealed class GameMoveOptions
    {
        public string SourcePath { get; set; }
        public string DestinationPath { get; set; }
        public bool CreateJunction { get; set; }
        public long MarginBytes { get; set; }

        /// <summary>
        /// Older junction paths (for example the path a game launcher still uses) that should be
        /// repointed to the new destination after the move.
        /// </summary>
        public IList<string> RepointLinkPaths { get; set; }

        /// <summary>
        /// Extra paths (for example the old junction location) whose processes should also block a move.
        /// </summary>
        public IList<string> AdditionalWatchPaths { get; set; }

        public GameMoveOptions()
        {
            CreateJunction = true;
            MarginBytes = 256L * 1024 * 1024;
            RepointLinkPaths = new List<string>();
            AdditionalWatchPaths = new List<string>();
        }
    }

    public sealed class MoveValidationResult
    {
        public bool IsValid { get; set; }
        public string Message { get; set; }
        public string NormalizedSourcePath { get; set; }
        public string NormalizedDestinationPath { get; set; }
        public FolderStats SourceStats { get; set; }
        public long DestinationFreeBytes { get; set; }
        public long FreeBytesAfterMove { get; set; }
        public string DestinationRoot { get; set; }
        public IList<string> RunningProcesses { get; set; }

        public MoveValidationResult()
        {
            RunningProcesses = new List<string>();
        }
    }

    public sealed class MoveResult
    {
        public bool Success { get; set; }
        public bool Cancelled { get; set; }
        public string SourcePath { get; set; }
        public string DestinationPath { get; set; }
        public long TotalBytes { get; set; }
        public int TotalFiles { get; set; }
        public TimeSpan Elapsed { get; set; }
        public bool JunctionCreated { get; set; }
        public string Warning { get; set; }
        public string Message { get; set; }
    }

    public sealed class GameMoveException : Exception
    {
        public GameMoveException(string message) : base(message) { }
        public GameMoveException(string message, Exception inner) : base(message, inner) { }
    }
}
