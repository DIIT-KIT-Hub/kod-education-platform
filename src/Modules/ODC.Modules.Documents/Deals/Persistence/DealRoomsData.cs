using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.Deals.Persistence;

/// <summary>
/// The sets of the deal rooms in the organization's database.
/// </summary>
internal static class DealRoomsData
{
    extension(OrganizationDbContext db)
    {
        /// <summary>
        /// Gets the rooms.
        /// </summary>
        public DbSet<DealRoom> DealRooms => db.Set<DealRoom>();

        /// <summary>
        /// Gets the people of the rooms, those who left among them.
        /// </summary>
        public DbSet<DealRoomMember> DealRoomMembers => db.Set<DealRoomMember>();

        /// <summary>
        /// Gets the documents of the rooms.
        /// </summary>
        public DbSet<DealRoomDocument> DealRoomDocuments => db.Set<DealRoomDocument>();

        /// <summary>
        /// Gets the events of the rooms.
        /// </summary>
        public DbSet<DealRoomEvent> DealRoomEvents => db.Set<DealRoomEvent>();

        /// <summary>
        /// Gets the files offered in the rooms.
        /// </summary>
        public DbSet<DealRoomOffer> DealRoomOffers => db.Set<DealRoomOffer>();
    }
}
