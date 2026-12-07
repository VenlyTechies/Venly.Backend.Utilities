using Microsoft.AspNetCore.Authorization;
using Venly.Backend.Common.Authentication;
using Venly.Backend.Common.Errors;

namespace Venly.Backend.Common;

/// <summary>
/// A back-office route for a signed-in Eventspaces staff member. Eventspaces staff live in Eventspaces' IdentityService,
/// not SendGram's AdminService, so the policy accepts only <c>eventspaces_staff</c> tokens: a SendGram staff token, an
/// Eventspaces person and a SendGram customer are all refused. Which permission the route needs is declared and enforced
/// at the Eventspaces gateway; this class establishes that the caller is Eventspaces staff and who they are.
/// </summary>
[Authorize(Policy = SendGramAuth.EventspacesStaffOnlyPolicy)]
public abstract class EventspacesStaffController : ClientController
{
    /// <summary>The staff id comes from the validated token and never from the path or body.</summary>
    protected string StaffId =>
        User.FindFirst(SendGramAuth.SubjectClaim)?.Value
        ?? throw UnauthorizedException.MissingClaim(SendGramAuth.SubjectClaim).DumpLocation();
}
