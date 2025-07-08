using MongoDB.Driver;
using TechnicalInterview.Models;
using System.Threading.Tasks;
using System;
using System.Linq;

namespace TechnicalInterview.Services
{
    public class AuthenticationService
    {
        private readonly IMongoCollection<RegisteredUser> _users;

        public AuthenticationService()
        {
            try
            {
                Console.WriteLine("Initializing AuthenticationService...");
                var client = new MongoClient("mongodb://localhost:27017");
                var database = client.GetDatabase("examRegistration");
                _users = database.GetCollection<RegisteredUser>("users");
                Console.WriteLine("Successfully connected to MongoDB");

                // Print the number of users in the database
                var count = _users.CountDocuments(FilterDefinition<RegisteredUser>.Empty);
                Console.WriteLine($"Found {count} users in the database");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"MongoDB Connection Error: {ex.Message}");
                throw;
            }
        }

        public async Task<bool> ValidateUserAsync(string email, string password)
        {
            try
            {
                Console.WriteLine($"\n=== Login Attempt ===");
                Console.WriteLine($"Email: {email}");
                Console.WriteLine($"Password length: {password?.Length ?? 0}");

                // First, let's check if the email exists
                var emailFilter = Builders<RegisteredUser>.Filter.Eq("email", email);
                var userByEmail = await _users.Find(emailFilter).FirstOrDefaultAsync();

                if (userByEmail == null)
                {
                    Console.WriteLine("❌ Email not found in database");
                    // List all emails in database for debugging
                    var allUsers = await _users.Find(_ => true).ToListAsync();
                    Console.WriteLine("\nAll emails in database:");
                    foreach (var u in allUsers)
                    {
                        Console.WriteLine($"- {u.Email}");
                    }
                    return false;
                }

                Console.WriteLine("✅ Email found in database");
                Console.WriteLine($"User details:");
                Console.WriteLine($"- Name: {userByEmail.FirstName} {userByEmail.LastName}");
                Console.WriteLine($"- Email verified: {userByEmail.IsEmailVerified}");
                Console.WriteLine($"- Stored password length: {userByEmail.Password?.Length ?? 0}");
                Console.WriteLine($"- Input password length: {password?.Length ?? 0}");

                // Now check both email and password
                var filter = Builders<RegisteredUser>.Filter.And(
                    Builders<RegisteredUser>.Filter.Eq("email", email),
                    Builders<RegisteredUser>.Filter.Eq("password", password)
                );

                var user = await _users.Find(filter).FirstOrDefaultAsync();
                var isAuthenticated = user != null;

                if (isAuthenticated)
                {
                    Console.WriteLine("✅ Password match successful!");
                    Console.WriteLine($"Successfully authenticated user: {user.FirstName} {user.LastName}");
                }
                else
                {
                    Console.WriteLine("❌ Password does not match");
                    Console.WriteLine($"Stored password: {userByEmail.Password}");
                    Console.WriteLine($"Input password: {password}");
                }

                return isAuthenticated;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Authentication error: {ex.Message}");
                Console.WriteLine($"Stack trace: {ex.StackTrace}");
                return false;
            }
        }

        public async Task<bool> IsEmailVerifiedAsync(string email)
        {
            try
            {
                var filter = Builders<RegisteredUser>.Filter.And(
                    Builders<RegisteredUser>.Filter.Eq("email", email),
                    Builders<RegisteredUser>.Filter.Eq("isEmailVerified", true)
                );
                
                var verifiedUsers = await _users.Find(filter).ToListAsync();
                return verifiedUsers.Any();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Email verification check error: {ex.Message}");
                return false;
            }
        }

        // Debug method to check user in database
        public async Task<bool> CheckUserInDatabase(string email)
        {
            try
            {
                Console.WriteLine("\nDebug: Checking user details in database");
                var user = await _users.Find(u => u.Email == email).FirstOrDefaultAsync();
                
                if (user != null)
                {
                    Console.WriteLine("User found in database:");
                    Console.WriteLine($"Email: {user.Email}");
                    Console.WriteLine($"Name: {user.FirstName} {user.LastName}");
                    Console.WriteLine($"Password length: {user.Password?.Length ?? 0} characters");
                    return true;
                }
                else
                {
                    Console.WriteLine("User not found in database");
                    
                    // List all emails in database for debugging
                    var allUsers = await _users.Find(_ => true).ToListAsync();
                    Console.WriteLine("\nAll emails in database:");
                    foreach (var u in allUsers)
                    {
                        Console.WriteLine($"- {u.Email}");
                    }
                    return false;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Debug check error: {ex.Message}");
                return false;
            }
        }
    }
} 