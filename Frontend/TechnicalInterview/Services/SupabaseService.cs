using Supabase;
using System;
using System.IO;
using System.Threading.Tasks;
using Supabase.Storage;
using TechnicalInterview.Config;

namespace TechnicalInterview.Services
{
    public class SupabaseService
    {
        private readonly Supabase.Client _supabaseClient;
        private readonly string _bucketName;

        public SupabaseService(SupabaseSettings settings)
        {
            var options = new Supabase.SupabaseOptions
            {
                AutoRefreshToken = true,
                AutoConnectRealtime = true
            };

            _supabaseClient = new Supabase.Client(settings.Url, settings.Key, options);
            _bucketName = settings.BucketName;
        }

        private async Task EnsureBucketExistsAsync()
        {
            try
            {
                await _supabaseClient.Storage.From(_bucketName).List();
            }
            catch
            {
                await _supabaseClient.Storage.CreateBucket(_bucketName, new BucketUpsertOptions 
                { 
                    Public = true 
                });
                Console.WriteLine($"Created bucket: {_bucketName}");
            }
        }

        public async Task<string> UploadImageAsync(byte[] imageBytes, string fileName)
        {
            try
            {
                await EnsureBucketExistsAsync();

                var uniqueFileName = $"{fileName}_{DateTime.UtcNow:yyyyMMddHHmmss}.jpg";

                await _supabaseClient.Storage
                    .From(_bucketName)
                    .Upload(imageBytes, uniqueFileName);

                var fileUrl = _supabaseClient.Storage
                    .From(_bucketName)
                    .GetPublicUrl(uniqueFileName);

                return fileUrl;
            }
            catch (Exception ex)
            {
                throw new Exception($"Failed to upload image to Supabase: {ex.Message}", ex);
            }
        }

        public async Task<string> UploadAudioAsync(byte[] audioBytes, string fileName)
        {
            try
            {
                Console.WriteLine($"SupabaseService: Starting audio upload for file: {fileName}");
                Console.WriteLine($"SupabaseService: Audio bytes size: {audioBytes.Length}");
                
                await EnsureBucketExistsAsync();
                Console.WriteLine($"SupabaseService: Bucket {_bucketName} exists");

                // Set the correct MIME type for MP3
                var fileOptions = new Supabase.Storage.FileOptions
                {
                    ContentType = "audio/mpeg"
                };

                Console.WriteLine($"SupabaseService: Uploading to bucket {_bucketName}...");
                await _supabaseClient.Storage
                    .From(_bucketName)
                    .Upload(audioBytes, fileName, fileOptions);
                Console.WriteLine($"SupabaseService: Upload completed successfully");

                var fileUrl = _supabaseClient.Storage
                    .From(_bucketName)
                    .GetPublicUrl(fileName);
                Console.WriteLine($"SupabaseService: Generated URL: {fileUrl}");

                return fileUrl;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"SupabaseService: Error during upload - {ex.Message}");
                Console.WriteLine($"SupabaseService: Stack trace - {ex.StackTrace}");
                throw new Exception($"Failed to upload audio to Supabase: {ex.Message}", ex);
            }
        }
    }
} 