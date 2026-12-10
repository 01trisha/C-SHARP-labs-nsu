using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SkipMaster.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            //эти таблицы могла создать старая версия лабы, оставляем записи на месте
            migrationBuilder.Sql("""
                create table if not exists semesters (
                    id bigint generated always as identity primary key,
                    seed integer not null
                );

                create table if not exists teacher_rules (
                    semester_id bigint not null references semesters(id),
                    subject integer not null check (subject between 0 and 5),
                    kind text not null,
                    subject_a integer check (subject_a between 0 and 5),
                    subject_b integer check (subject_b between 0 and 5),
                    primary key (semester_id, subject),
                    check (
                        (kind = 'random' and subject_a is null and subject_b is null) or
                        (kind = 'follow' and subject_a is not null and subject_b is null) or
                        (kind = 'xor' and subject_a is not null and subject_b is not null and subject_a <> subject_b)
                    )
                );

                create table if not exists simulation_days (
                    semester_id bigint not null references semesters(id),
                    day integer not null check (day between 1 and 100),
                    attended boolean[] not null check (cardinality(attended) = 6),
                    asked boolean[] not null check (cardinality(asked) = 6),
                    total_pleasure integer not null check (total_pleasure >= 0),
                    expelled_on integer check (expelled_on between 0 and 5),
                    primary key (semester_id, day)
                );
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "simulation_days");

            migrationBuilder.DropTable(
                name: "teacher_rules");

            migrationBuilder.DropTable(
                name: "semesters");
        }
    }
}
