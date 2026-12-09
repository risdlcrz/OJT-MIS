using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OJTMISApi.Services;

namespace OJTMISApi.Controllers
{
    /// <summary>
    /// Serves profile pictures saved by <see cref="AvatarStore"/>. Open to
    /// anyone with the link, because an &lt;img&gt; cannot send the sign-in
    /// token; each file name is 128 random bits, so links cannot be guessed.
    /// </summary>
    [ApiController]
    [Route("api/avatars")]
    [AllowAnonymous]
    public class AvatarsController : ControllerBase
    {
        private readonly AvatarStore _avatars;

        public AvatarsController(AvatarStore avatars) => _avatars = avatars;

        /// <summary>GET: api/avatars/{fileName}</summary>
        [HttpGet("{fileName}")]
        public IActionResult Get(string fileName)
        {
            if (!_avatars.TryResolve(fileName, out var path, out var contentType))
            {
                return NotFound();
            }

            // A new upload always gets a new name, so a file never changes.
            Response.Headers.CacheControl = "private, max-age=31536000, immutable";
            return PhysicalFile(path, contentType);
        }
    }
}
