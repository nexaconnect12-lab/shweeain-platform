using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Listing.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ListingErasure : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "owner_deleted_at",
                schema: "listing",
                table: "listing",
                type: "timestamp with time zone",
                nullable: true);

            // Retention (ADR-0019). The history tables stay append-only for the runtime role; this function, with the
            // owner's rights, erases whole listings, only ended ones that did not change meanwhile.
            migrationBuilder.Sql("""
                CREATE FUNCTION listing.erase_ended_listings(p_ids uuid[], p_unchanged_since timestamptz) RETURNS integer
                LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
                DECLARE
                  v_ids uuid[];
                  v_properties uuid[];
                BEGIN
                  SELECT array_agg(l.id), array_agg(DISTINCT l.property_id) INTO v_ids, v_properties
                  FROM (SELECT id, property_id FROM listing.listing
                        WHERE id = ANY(p_ids) AND state IN ('rented', 'expired', 'archived', 'rejected', 'removed') AND (updated_at <= p_unchanged_since OR owner_deleted_at IS NOT NULL)
                        ORDER BY id FOR UPDATE) l;
                  IF v_ids IS NULL THEN
                    RETURN 0;
                  END IF;
                  DELETE FROM listing.listing_history WHERE listing_id = ANY(v_ids);
                  DELETE FROM listing.listing_publication WHERE listing_id = ANY(v_ids);
                  DELETE FROM listing.listing_repost WHERE listing_id = ANY(v_ids);
                  DELETE FROM listing.listing_daily_stat WHERE listing_id = ANY(v_ids);
                  DELETE FROM listing.listing WHERE id = ANY(v_ids);
                  DELETE FROM listing.property p WHERE p.id = ANY(v_properties)
                    AND NOT EXISTS (SELECT 1 FROM listing.listing l WHERE l.property_id = p.id);
                  RETURN cardinality(v_ids);
                END $$;
                REVOKE ALL ON FUNCTION listing.erase_ended_listings(uuid[], timestamptz) FROM PUBLIC;
                DO $$
                BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'shweeain_core') THEN
                    GRANT EXECUTE ON FUNCTION listing.erase_ended_listings(uuid[], timestamptz) TO shweeain_core;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION listing.erase_ended_listings(uuid[], timestamptz);");

            migrationBuilder.DropColumn(
                name: "owner_deleted_at",
                schema: "listing",
                table: "listing");
        }
    }
}
