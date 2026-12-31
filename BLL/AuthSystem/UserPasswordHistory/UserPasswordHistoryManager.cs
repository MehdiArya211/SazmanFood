using BLL.Interface;
using Domain.Entities;
using Infrastructure.Data;
using Microsoft.AspNetCore.Http;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Utilities.Extentions;
using Utilities;

namespace BLL
{
    public class UserPasswordHistoryManager : Manager<UserPasswordHistory, ApplicationContext>, IUserPasswordHistoryManager
    {
        public UserPasswordHistoryManager(DbContexts contexts, IHttpContextAccessor httpContextAccessor) : base(contexts, httpContextAccessor)
        {
        }

        public bool CheckPasswordHistory(long UserId, string Password, bool StatusSave)
        {
            var normalizedPassword = Password?.Trim().ToEnglishNumber();
            var repeated = IsPasswordInHistory(UserId, normalizedPassword);
            if (repeated || string.IsNullOrWhiteSpace(normalizedPassword))
                return repeated;

            var limit = Math.Max(0, UOW.Constants.GetCountPasswordHistoryRepaed() ?? 3);
            if (limit == 0)
                return false;

            // پس از ثبت رمز جدید فقط آخرین N سابقه نگه داشته شود.
            var history = UOW.PasswordHistorys.GetAll()
                .Where(x => x.UserId == UserId)
                .OrderBy(x => x.Id)
                .ToList();
            var removeCount = Math.Max(0, history.Count - limit + 1);
            foreach (var oldEntry in history.Take(removeCount))
                UOW.PasswordHistorys.Remove(oldEntry);

            var entry = new UserPasswordHistory
            {
                UserId = UserId,
                StatusSave = StatusSave,
                ExpPassword = false,
                Password = PasswordCredential.Create(normalizedPassword),
                ChangDate = DateTime.Now,
            };
            base.Create(entry);
            return false;
        }

        public bool IsPasswordInHistory(long UserId, string Password)
        {
            var normalizedPassword = Password?.Trim().ToEnglishNumber();
            if (string.IsNullOrWhiteSpace(normalizedPassword))
                return false;

            var limit = Math.Max(0, UOW.Constants.GetCountPasswordHistoryRepaed() ?? 3);
            if (limit == 0)
                return false;

            var passwordHash = normalizedPassword.EncodePasswordMd5();
            return UOW.PasswordHistorys.GetAll()
                .Where(x => x.UserId == UserId)
                .OrderByDescending(x => x.Id)
                .Take(limit)
                .Any(x => PasswordCredential.IsModern(x.Password)
                    ? PasswordCredential.Verify(x.Password, normalizedPassword)
                    : string.Equals(x.Password, passwordHash, StringComparison.Ordinal));
        }

    }
}
