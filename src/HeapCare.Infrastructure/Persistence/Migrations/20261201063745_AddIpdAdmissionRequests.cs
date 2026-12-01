using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HeapCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddIpdAdmissionRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "SourceAdmissionRequestId",
                table: "inpatient_admissions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_opd_encounters_TenantId_HospitalId_Id_PatientId",
                table: "opd_encounters",
                columns: new[] { "TenantId", "HospitalId", "Id", "PatientId" });

            migrationBuilder.CreateTable(
                name: "inpatient_admission_requests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    EncounterId = table.Column<Guid>(type: "uuid", nullable: false),
                    SourceDepartmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestedDepartmentId = table.Column<Guid>(type: "uuid", nullable: true),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    RequestedByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    RequestedBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    RequestedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ApprovedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ApprovedByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    ApprovedBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    ApprovalReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    RejectedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RejectedByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    RejectedBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    RejectionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CancelledAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CancelledByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    CancelledBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    CancellationReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_inpatient_admission_requests", x => x.Id);
                    table.UniqueConstraint("AK_inpatient_admission_requests_TenantId_HospitalId_Id", x => new { x.TenantId, x.HospitalId, x.Id });
                    table.CheckConstraint("CK_inpatient_admission_requests_decision_attribution", "(\"Status\" = 'Pending'\n    AND \"ApprovedAtUtc\" IS NULL AND \"ApprovedByIssuer\" IS NULL AND \"ApprovedBySubject\" IS NULL AND \"ApprovalReason\" IS NULL\n    AND \"RejectedAtUtc\" IS NULL AND \"RejectedByIssuer\" IS NULL AND \"RejectedBySubject\" IS NULL AND \"RejectionReason\" IS NULL\n    AND \"CancelledAtUtc\" IS NULL AND \"CancelledByIssuer\" IS NULL AND \"CancelledBySubject\" IS NULL AND \"CancellationReason\" IS NULL)\nOR (\"Status\" = 'Approved'\n    AND \"ApprovedAtUtc\" IS NOT NULL AND \"ApprovedByIssuer\" IS NOT NULL AND \"ApprovedBySubject\" IS NOT NULL AND length(trim(\"ApprovalReason\")) BETWEEN 1 AND 500\n    AND \"RejectedAtUtc\" IS NULL AND \"RejectedByIssuer\" IS NULL AND \"RejectedBySubject\" IS NULL AND \"RejectionReason\" IS NULL\n    AND \"CancelledAtUtc\" IS NULL AND \"CancelledByIssuer\" IS NULL AND \"CancelledBySubject\" IS NULL AND \"CancellationReason\" IS NULL)\nOR (\"Status\" = 'Rejected'\n    AND \"RejectedAtUtc\" IS NOT NULL AND \"RejectedByIssuer\" IS NOT NULL AND \"RejectedBySubject\" IS NOT NULL AND length(trim(\"RejectionReason\")) BETWEEN 1 AND 500\n    AND \"ApprovedAtUtc\" IS NULL AND \"ApprovedByIssuer\" IS NULL AND \"ApprovedBySubject\" IS NULL AND \"ApprovalReason\" IS NULL\n    AND \"CancelledAtUtc\" IS NULL AND \"CancelledByIssuer\" IS NULL AND \"CancelledBySubject\" IS NULL AND \"CancellationReason\" IS NULL)\nOR (\"Status\" = 'Cancelled'\n    AND \"CancelledAtUtc\" IS NOT NULL AND \"CancelledByIssuer\" IS NOT NULL AND \"CancelledBySubject\" IS NOT NULL AND length(trim(\"CancellationReason\")) BETWEEN 1 AND 500\n    AND \"ApprovedAtUtc\" IS NULL AND \"ApprovedByIssuer\" IS NULL AND \"ApprovedBySubject\" IS NULL AND \"ApprovalReason\" IS NULL\n    AND \"RejectedAtUtc\" IS NULL AND \"RejectedByIssuer\" IS NULL AND \"RejectedBySubject\" IS NULL AND \"RejectionReason\" IS NULL)");
                    table.CheckConstraint("CK_inpatient_admission_requests_reason", "length(trim(\"Reason\")) BETWEEN 1 AND 500");
                    table.CheckConstraint("CK_inpatient_admission_requests_requester_identity", "length(trim(\"RequestedByIssuer\")) BETWEEN 1 AND 255 AND length(trim(\"RequestedBySubject\")) BETWEEN 1 AND 255");
                    table.CheckConstraint("CK_inpatient_admission_requests_status", "\"Status\" IN ('Pending', 'Approved', 'Rejected', 'Cancelled')");
                    table.ForeignKey(
                        name: "FK_inpatient_admission_requests_departments_TenantId_HospitalI~",
                        columns: x => new { x.TenantId, x.HospitalId, x.RequestedDepartmentId },
                        principalTable: "departments",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_inpatient_admission_requests_departments_TenantId_Hospital~1",
                        columns: x => new { x.TenantId, x.HospitalId, x.SourceDepartmentId },
                        principalTable: "departments",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_inpatient_admission_requests_hospital_patient_registrations~",
                        columns: x => new { x.TenantId, x.HospitalId, x.PatientId },
                        principalTable: "hospital_patient_registrations",
                        principalColumns: new[] { "TenantId", "HospitalId", "PatientId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_inpatient_admission_requests_hospitals_TenantId_HospitalId",
                        columns: x => new { x.TenantId, x.HospitalId },
                        principalTable: "hospitals",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_inpatient_admission_requests_opd_encounters_TenantId_Hospit~",
                        columns: x => new { x.TenantId, x.HospitalId, x.EncounterId, x.PatientId },
                        principalTable: "opd_encounters",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id", "PatientId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_inpatient_admission_requests_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "inpatient_admission_request_audits",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    AdmissionRequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    EncounterId = table.Column<Guid>(type: "uuid", nullable: false),
                    AdmissionId = table.Column<Guid>(type: "uuid", nullable: true),
                    EventType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ActorIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    ActorSubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    CorrelationId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    OccurredAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_inpatient_admission_request_audits", x => x.Id);
                    table.UniqueConstraint("AK_inpatient_admission_request_audits_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_inpatient_admission_request_audits_actor", "length(trim(\"ActorIssuer\")) BETWEEN 1 AND 255 AND length(trim(\"ActorSubject\")) BETWEEN 1 AND 255");
                    table.CheckConstraint("CK_inpatient_admission_request_audits_correlation", "length(trim(\"CorrelationId\")) BETWEEN 1 AND 64");
                    table.CheckConstraint("CK_inpatient_admission_request_audits_event", "\"EventType\" IN ('RequestSubmitted', 'RequestApproved', 'RequestRejected', 'RequestCancelled', 'AdmissionCreated')");
                    table.CheckConstraint("CK_inpatient_admission_request_audits_reason", "length(trim(\"Reason\")) BETWEEN 1 AND 500");
                    table.ForeignKey(
                        name: "FK_inpatient_admission_request_audits_hospital_patient_registr~",
                        columns: x => new { x.TenantId, x.HospitalId, x.PatientId },
                        principalTable: "hospital_patient_registrations",
                        principalColumns: new[] { "TenantId", "HospitalId", "PatientId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_inpatient_admission_request_audits_inpatient_admission_requ~",
                        columns: x => new { x.TenantId, x.HospitalId, x.AdmissionRequestId },
                        principalTable: "inpatient_admission_requests",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_inpatient_admission_request_audits_inpatient_admissions_Ten~",
                        columns: x => new { x.TenantId, x.HospitalId, x.AdmissionId },
                        principalTable: "inpatient_admissions",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_inpatient_admission_request_audits_opd_encounters_TenantId_~",
                        columns: x => new { x.TenantId, x.HospitalId, x.EncounterId, x.PatientId },
                        principalTable: "opd_encounters",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id", "PatientId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_inpatient_admission_request_audits_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_inpatient_admissions_TenantId_HospitalId_SourceAdmissionReq~",
                table: "inpatient_admissions",
                columns: new[] { "TenantId", "HospitalId", "SourceAdmissionRequestId" },
                unique: true,
                filter: "\"SourceAdmissionRequestId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_inpatient_admission_request_audits_TenantId_AdmissionReques~",
                table: "inpatient_admission_request_audits",
                columns: new[] { "TenantId", "AdmissionRequestId", "OccurredAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_inpatient_admission_request_audits_TenantId_HospitalId_Adm~1",
                table: "inpatient_admission_request_audits",
                columns: new[] { "TenantId", "HospitalId", "AdmissionId", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_inpatient_admission_request_audits_TenantId_HospitalId_Admi~",
                table: "inpatient_admission_request_audits",
                columns: new[] { "TenantId", "HospitalId", "AdmissionRequestId" });

            migrationBuilder.CreateIndex(
                name: "IX_inpatient_admission_request_audits_TenantId_HospitalId_Enco~",
                table: "inpatient_admission_request_audits",
                columns: new[] { "TenantId", "HospitalId", "EncounterId", "PatientId" });

            migrationBuilder.CreateIndex(
                name: "IX_inpatient_admission_request_audits_TenantId_HospitalId_Pati~",
                table: "inpatient_admission_request_audits",
                columns: new[] { "TenantId", "HospitalId", "PatientId" });

            migrationBuilder.CreateIndex(
                name: "IX_inpatient_admission_requests_TenantId_HospitalId_EncounterI~",
                table: "inpatient_admission_requests",
                columns: new[] { "TenantId", "HospitalId", "EncounterId", "PatientId" });

            migrationBuilder.CreateIndex(
                name: "IX_inpatient_admission_requests_TenantId_HospitalId_EncounterId",
                table: "inpatient_admission_requests",
                columns: new[] { "TenantId", "HospitalId", "EncounterId" },
                unique: true,
                filter: "\"Status\" = 'Pending'");

            migrationBuilder.CreateIndex(
                name: "IX_inpatient_admission_requests_TenantId_HospitalId_PatientId",
                table: "inpatient_admission_requests",
                columns: new[] { "TenantId", "HospitalId", "PatientId" });

            migrationBuilder.CreateIndex(
                name: "IX_inpatient_admission_requests_TenantId_HospitalId_RequestedD~",
                table: "inpatient_admission_requests",
                columns: new[] { "TenantId", "HospitalId", "RequestedDepartmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_inpatient_admission_requests_TenantId_HospitalId_SourceDepa~",
                table: "inpatient_admission_requests",
                columns: new[] { "TenantId", "HospitalId", "SourceDepartmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_inpatient_admission_requests_TenantId_HospitalId_Status_Req~",
                table: "inpatient_admission_requests",
                columns: new[] { "TenantId", "HospitalId", "Status", "RequestedAtUtc" });

            migrationBuilder.AddForeignKey(
                name: "FK_inpatient_admissions_inpatient_admission_requests_TenantId_~",
                table: "inpatient_admissions",
                columns: new[] { "TenantId", "HospitalId", "SourceAdmissionRequestId" },
                principalTable: "inpatient_admission_requests",
                principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_inpatient_admissions_inpatient_admission_requests_TenantId_~",
                table: "inpatient_admissions");

            migrationBuilder.DropTable(
                name: "inpatient_admission_request_audits");

            migrationBuilder.DropTable(
                name: "inpatient_admission_requests");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_opd_encounters_TenantId_HospitalId_Id_PatientId",
                table: "opd_encounters");

            migrationBuilder.DropIndex(
                name: "IX_inpatient_admissions_TenantId_HospitalId_SourceAdmissionReq~",
                table: "inpatient_admissions");

            migrationBuilder.DropColumn(
                name: "SourceAdmissionRequestId",
                table: "inpatient_admissions");
        }
    }
}
