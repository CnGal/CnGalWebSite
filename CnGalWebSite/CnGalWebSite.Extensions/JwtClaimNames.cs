namespace CnGalWebSite.Extensions
{
    /// <summary>
    /// 标准 JWT / OpenID Connect Claim 名称常量（RFC 7519 / OIDC Core），
    /// 避免基础扩展库依赖已弃用的 IdentityModel 包。
    /// </summary>
    public static class JwtClaimNames
    {
        public const string Subject = "sub";
        public const string Name = "name";
        public const string GivenName = "given_name";
        public const string FamilyName = "family_name";
        public const string Email = "email";
        public const string Role = "role";
    }
}
