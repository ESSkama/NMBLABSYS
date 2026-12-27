using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using NMHL.Models;

namespace NMHL.Data
{
    public class ApplicationDbContext : IdentityDbContext<IdentityUser>
    {
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
            : base(options)
        {
        }

        public DbSet<ConsultationRequest> ConsultationRequests { get; set; }
        public DbSet<ConsultationOption> ConsultationOptions { get; set; }

        // Entities
        public DbSet<Allergy> Allergies { get; set; }
        public DbSet<Condition> Conditions { get; set; }
        public DbSet<CategoryCondition> CategoryConditions { get; set; }
        public DbSet<CategoryAllergy> CategoryAllergies { get; set; }
        public DbSet<CategoryMedication> CategoryMedications { get; set; }
        public DbSet<Consumable> Consumables { get; set; }
        public DbSet<Doctor> Doctors { get; set; }
        public DbSet<Medication> Medications { get; set; }
        public DbSet<Order> Orders { get; set; }
        public DbSet<OrderConsumable> OrderConsumables { get; set; }
        public DbSet<Patient> Patients { get; set; }
        public DbSet<PatientAllergy> PatientAllergies { get; set; }
        public DbSet<PatientCondition> PatientConditions { get; set; }
        public DbSet<PatientMedication> PatientMedications { get; set; }
        public DbSet<PatientClinicalHistoryEvent> PatientClinicalHistoryEvents { get; set; }
        public DbSet<PatientMedicationCourse> PatientMedicationCourses { get; set; }
        public DbSet<MedicalHistoryConsent> MedicalHistoryConsents { get; set; }
        public DbSet<MedicalHistoryRecordAccess> MedicalHistoryRecordAccesses { get; set; } = null!;
        public DbSet<MedicalHistoryRecordAccessEvent> MedicalHistoryRecordAccessEvents { get; set; } = null!;
        public DbSet<VerifiedDoctorPatientAccess> VerifiedDoctorPatientAccesses { get; set; }
        public DbSet<DoctorClinicalEntry> DoctorClinicalEntries { get; set; }
        public DbSet<DoctorClinicalEntryEvent> DoctorClinicalEntryEvents { get; set; }
        // Patient changes to doctor-entered medical records; stored in the manually created SQL table.
        public DbSet<PatientClinicalEntryAudit> PatientClinicalEntryAudits { get; set; } = null!;
        public DbSet<Sample> Samples { get; set; }
        public DbSet<SampleType> SampleTypes { get; set; }
        public DbSet<Supplier> Suppliers { get; set; }
        public DbSet<Technician> Technicians { get; set; }
        public DbSet<TechnicianTestType> TechnicianTestTypes { get; set; }
        public DbSet<TestCategory> TestCategories { get; set; }
        public DbSet<TestRequest> TestRequests { get; set; }
        public DbSet<TestRequestDetail> TestRequestDetails { get; set; }
        public DbSet<TestReview> TestReviews { get; set; }
        public DbSet<TestResultHistoryEntry> TestResultHistoryEntries { get; set; }
        //public DbSet<TestResult> TestResults { get; set; }
        public DbSet<TestType> TestTypes { get; set; }
        public DbSet<TestTypeConsumable> TestTypeConsumables { get; set; }
        public DbSet<SuburbPostalCode> SuburbPostalCodes { get; set; }
        public DbSet<Province> Provinces { get; set; }
        public DbSet<City> Cities { get; set; }
        public DbSet<Suburb> Suburbs { get; set; }

        // ============================================
        // CONSENT MANAGEMENT TABLES
        // ============================================
        public DbSet<TestRequestAccess> TestRequestAccesses { get; set; }
        public DbSet<ConsentLog> ConsentLogs { get; set; }

        // ADDED: Stores notifications linked to doctors, patients and test requests.
        public DbSet<Notification> Notifications { get; set; }

        // OnModelCreating to configure the relationships and constraints
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            // IMPORTANT: Call base.OnModelCreating FIRST for Identity
            base.OnModelCreating(modelBuilder);
            modelBuilder.Entity<City>().Property<string>("LocationNameKey")
                .HasComputedColumnSql("CONVERT(nvarchar(100),UPPER(LTRIM(RTRIM(CityName)))) COLLATE Latin1_General_100_CI_AS", stored: true);
            modelBuilder.Entity<City>().HasIndex("ProvinceId", "LocationNameKey").IsUnique().HasDatabaseName("UX_Cities_Province_Name").HasFilter(null);
            modelBuilder.Entity<Suburb>().Property<string>("LocationNameKey")
                .HasComputedColumnSql("CONVERT(nvarchar(50),UPPER(LTRIM(RTRIM(SuburbName)))) COLLATE Latin1_General_100_CI_AS", stored: true);
            modelBuilder.Entity<Suburb>().HasIndex("CityId", "LocationNameKey").IsUnique().HasDatabaseName("UX_Suburbs_City_Name").HasFilter(null);
            modelBuilder.Entity<SuburbPostalCode>().HasIndex(p => new { p.SuburbId, p.Kind, p.Code })
                .IsUnique().HasDatabaseName("UX_SuburbPostalCodes");

            modelBuilder.Entity<PatientClinicalHistoryEvent>(entity =>
            {
                entity.ToTable("PatientClinicalHistoryEvents");
                entity.HasKey(e => e.PatientClinicalHistoryEventId);
                entity.HasIndex(e => new { e.PatientId, e.RecordType, e.CatalogueItemId, e.OccurredUtc });
                entity.Property(e => e.RecordType).HasMaxLength(20).IsRequired();
                entity.Property(e => e.EventType).HasMaxLength(32).IsRequired();
                entity.Property(e => e.ActorName).HasMaxLength(160).IsRequired();
                entity.Property(e => e.Reason).HasMaxLength(1000);
                entity.Property(e => e.BeforeJson).HasColumnType("nvarchar(max)");
                entity.Property(e => e.AfterJson).HasColumnType("nvarchar(max)");
                entity.HasOne<Patient>().WithMany().HasForeignKey(e => e.PatientId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne<Doctor>().WithMany().HasForeignKey(e => e.DoctorId).OnDelete(DeleteBehavior.Restrict);
            });
            modelBuilder.Entity<PatientMedicationCourse>(entity =>
            {
                entity.ToTable("PatientMedicationCourses");
                entity.HasKey(e => e.PatientMedicationCourseId);
                entity.HasIndex(e => new { e.PatientId, e.MedicationId, e.IsCurrent });
                entity.HasIndex(e => new { e.PatientId, e.MedicationId })
                    .IsUnique().HasFilter("[IsCurrent] = 1").HasDatabaseName("UX_PatientMedicationCourses_Current");
                entity.Property(e => e.Dosage).HasMaxLength(50).IsRequired();
                entity.Property(e => e.Frequency).HasMaxLength(50).IsRequired();
                entity.Property(e => e.Timing).HasMaxLength(100);
                entity.Property(e => e.DoctorNote).HasColumnType("nvarchar(max)");
                entity.Property(e => e.PrescribedByName).HasMaxLength(160).IsRequired();
                entity.Property(e => e.DiscontinuedReason).HasMaxLength(1000);
                entity.HasOne<Patient>().WithMany().HasForeignKey(e => e.PatientId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne<Medication>().WithMany().HasForeignKey(e => e.MedicationId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne<Doctor>().WithMany().HasForeignKey(e => e.PrescribedByDoctorId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne<Doctor>().WithMany().HasForeignKey(e => e.DiscontinuedByDoctorId).OnDelete(DeleteBehavior.Restrict);
            });
            modelBuilder.Entity<VerifiedDoctorPatientAccess>(entity =>
            {
                entity.ToTable("VerifiedDoctorPatientAccesses");
                entity.HasKey(x => x.VerifiedDoctorPatientAccessId);
                entity.HasIndex(x => new { x.PatientId, x.DoctorId }).IsUnique();
                entity.HasOne<Patient>().WithMany().HasForeignKey(x => x.PatientId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne<Doctor>().WithMany().HasForeignKey(x => x.DoctorId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<MedicalHistoryConsent>(entity =>
            {
                entity.ToTable("MedicalHistoryConsents");
                entity.HasKey(x => x.MedicalHistoryConsentId);
                entity.Property(x => x.Status).HasMaxLength(20).IsRequired();
                entity.HasIndex(x => new { x.PatientId, x.DoctorId }).IsUnique()
                    .HasDatabaseName("UX_MHC_PatientDoctor");
                entity.HasOne(x => x.Patient).WithMany().HasForeignKey(x => x.PatientId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(x => x.Doctor).WithMany().HasForeignKey(x => x.DoctorId)
                    .OnDelete(DeleteBehavior.Restrict);
            });
            modelBuilder.Entity<DoctorClinicalEntry>(entity =>
            {
                entity.ToTable("DoctorClinicalEntries");
                entity.HasKey(x => x.DoctorClinicalEntryId);
                entity.Property(x => x.RecordType).HasMaxLength(20).IsRequired();
                entity.HasIndex(x => new { x.PatientId, x.DoctorId, x.RecordType });
                entity.HasIndex(x => new { x.PatientId, x.DoctorId, x.RecordType, x.CatalogueItemId })
                    .IsUnique().HasFilter("[IsActive] = 1")
                    .HasDatabaseName("UX_DCE_OneActivePerDoctorItem");
                entity.HasOne(x => x.Patient).WithMany().HasForeignKey(x => x.PatientId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(x => x.Doctor).WithMany().HasForeignKey(x => x.DoctorId)
                    .OnDelete(DeleteBehavior.Restrict);
            });
            modelBuilder.Entity<DoctorClinicalEntryEvent>(entity =>
            {
                entity.ToTable("DoctorClinicalEntryEvents");
                entity.HasKey(x => x.DoctorClinicalEntryEventId);
                entity.Property(x => x.Action).HasMaxLength(30).IsRequired();
                entity.HasIndex(x => new { x.DoctorClinicalEntryId, x.OccurredUtc });
                entity.HasOne(x => x.Entry).WithMany().HasForeignKey(x => x.DoctorClinicalEntryId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne<Doctor>().WithMany().HasForeignKey(x => x.ActorDoctorId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // Result history belongs to a test, with no direct patient relationship.
            modelBuilder.Entity<TestResultHistoryEntry>(entity =>
            {
                entity.HasKey(h => h.TestResultHistoryEntryId);

                entity.HasOne(h => h.TestRequestDetail)
                    .WithMany()
                    .HasForeignKey(h => h.TestRequestDetailId)
                    .OnDelete(DeleteBehavior.Restrict);

                // Supports retrieving a test's history in chronological order.
                entity.HasIndex(h => new
                {
                    h.TestRequestDetailId,
                    h.OccurredAt,
                    h.TestResultHistoryEntryId
                });
            });

            modelBuilder.Entity<ConsultationRequest>().HasOne(a => a.TestRequest)
                .WithMany().HasForeignKey(a => a.TestRequestId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<ConsultationRequest>().HasOne(a => a.Doctor)
                .WithMany().HasForeignKey(a => a.DoctorId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<ConsultationRequest>().HasIndex(a => a.TestRequestId)
                .IsUnique().HasFilter("[Status] = 0");
            modelBuilder.Entity<ConsultationRequest>().HasIndex(a => new { a.DoctorId, a.ConfirmedStartUtc })
                .IsUnique().HasFilter("[ConfirmedStartUtc] IS NOT NULL");
            modelBuilder.Entity<ConsultationOption>().HasOne(o => o.ConsultationRequest)
                .WithMany(a => a.Options).HasForeignKey(o => o.ConsultationRequestId).OnDelete(DeleteBehavior.Cascade);
            modelBuilder.Entity<ConsultationOption>().HasIndex(o => new { o.ConsultationRequestId, o.StartUtc }).IsUnique();


            // SEED ROLES FOR IDENTITY 
            modelBuilder.Entity<IdentityRole>().HasData(
                new IdentityRole
                {
                    Id = "1",
                    Name = "Admin",
                    NormalizedName = "ADMIN"
                },
                new IdentityRole
                {
                    Id = "2",
                    Name = "Manager",
                    NormalizedName = "MANAGER"
                },
                new IdentityRole
                {
                    Id = "3",
                    Name = "Patient",
                    NormalizedName = "PATIENT"
                },
                new IdentityRole
                {
                    Id = "4",
                    Name = "Doctor",
                    NormalizedName = "DOCTOR"
                },
                new IdentityRole
                {
                    Id = "5",
                    Name = "Technician",
                    NormalizedName = "TECHNICIAN"
                }
            );

            modelBuilder.Entity<Province>().HasData(
                new Province
                {
                    ProvinceId = 1,
                    ProvinceName = "Eastern Cape",
                    ProvinceCode = "EC",
                    CreatedDate = new DateTime(2024, 1, 1),
                    CreatedBy = "System",
                    IsActive = true
                }
            );

            modelBuilder.Entity<City>().HasData(
                new City
                {
                    CityId = 1,
                    CityName = "Gqeberha (Port Elizabeth)",
                    ProvinceId = 1,
                    CreatedDate = new DateTime(2024, 1, 1),
                    CreatedBy = "System",
                    IsActive = true
                }
            );

            /* >>>>>> Test Catalog <<<<<< */

            // TestType > TestCategory (many-to-one)
            modelBuilder.Entity<TestType>()
                .HasOne(t => t.TestCategory)
                .WithMany(tc => tc.TestTypes)
                .HasForeignKey(t => t.TestCategoryId);

            modelBuilder.Entity<TestType>()
                .HasIndex(t => t.TestName)
                .IsUnique();

            modelBuilder.Entity<TestCategory>()
                .HasIndex(tc => tc.CategoryName)
                .IsUnique();

            // TestTypeConsumable
            // many-to-many relationship between TestType and Consumable
            modelBuilder.Entity<TestTypeConsumable>()
                .HasKey(tc => tc.TestTypeConsumableId); // 👈 USE THE IDENTITY PRIMARY KEY

            modelBuilder.Entity<TestTypeConsumable>()
                .HasOne(tc => tc.TestType)
                .WithMany(t => t.TestTypeConsumables)
                .HasForeignKey(tc => tc.TestTypeId)
                .OnDelete(DeleteBehavior.Cascade); // 👈 Good practice for link tables

            modelBuilder.Entity<TestTypeConsumable>()
                .HasOne(tc => tc.Consumable)
                .WithMany(c => c.TestTypeConsumables)
                .HasForeignKey(tc => tc.ConsumableId)
                .OnDelete(DeleteBehavior.Restrict);
            // Define the Composite Primary Key
            modelBuilder.Entity<TechnicianTestType>()
                .HasKey(tt => new
                {
                    tt.TechnicianId,
                    tt.TestTypeId
                });

            // Configure Technician -> TechnicianTestType relationship
            modelBuilder.Entity<TechnicianTestType>()
                .HasOne(tt => tt.Technician)
                .WithMany(t => t.TechnicianTestTypes)
                .HasForeignKey(tt => tt.TechnicianId)
                .OnDelete(DeleteBehavior.Restrict);

            // Configure TestType > TechnicianTestType relationship
            modelBuilder.Entity<TechnicianTestType>()
                .HasOne(tt => tt.TestType)
                .WithMany(t => t.TechnicianTestTypes)
                .HasForeignKey(tt => tt.TestTypeId)
                .OnDelete(DeleteBehavior.Restrict);

            /* >>>>>> Suppliers / Consumable / Orders <<<<<< */

            modelBuilder.Entity<Supplier>()
                .HasIndex(s => s.SupplierName)
                .IsUnique();

            // Consumable > Supplier
            modelBuilder.Entity<Consumable>()
                .HasOne(c => c.Supplier)
                .WithMany(s => s.Consumables)
                .HasForeignKey(c => c.SupplierId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Consumable>()
                .HasIndex(c => c.ConsumableName)
                .IsUnique();

            // Order > Supplier
            modelBuilder.Entity<Order>()
                .HasOne(o => o.Supplier)
                .WithMany(s => s.Orders)
                .HasForeignKey(o => o.SupplierId)
                .OnDelete(DeleteBehavior.Restrict);

            // OrderConsumable > Order
            modelBuilder.Entity<OrderConsumable>()
                .HasOne(oc => oc.Order)
                .WithMany(o => o.OrderConsumables)
                .HasForeignKey(oc => oc.OrderId)
                .OnDelete(DeleteBehavior.Cascade);

            // OrderConsumable > Consumable
            modelBuilder.Entity<OrderConsumable>()
                .HasOne(oc => oc.Consumable)
                .WithMany(c => c.OrderConsumables)
                .HasForeignKey(oc => oc.ConsumableId)
                .OnDelete(DeleteBehavior.Restrict);

            /* >>>>>> People unique constraints <<<<<< */

            modelBuilder.Entity<Doctor>()
                .HasIndex(d => d.HPCSANumber)
                .IsUnique();

            modelBuilder.Entity<Doctor>()
                .HasIndex(d => d.Email)
                .IsUnique();

            // ADDED:
            // Doctor has one Identity account and each Identity account
            // may belong to only one Doctor profile.
            modelBuilder.Entity<Doctor>()
                .HasOne(d => d.IdentityUser)
                .WithOne()
                .HasForeignKey<Doctor>(d => d.IdentityUserId)
                .OnDelete(DeleteBehavior.Restrict);

            // ADDED:
            // Prevents one Identity account from being linked to multiple doctors.
            modelBuilder.Entity<Doctor>()
                .HasIndex(d => d.IdentityUserId)
                .IsUnique();

            modelBuilder.Entity<Patient>()
                .HasIndex(p => p.IDNumber)
                .IsUnique();

            modelBuilder.Entity<Patient>()
                .HasIndex(p => p.Email)
                .IsUnique();

            // ADDED:
            // Patient has one Identity account and each Identity account
            // may belong to only one Patient profile.
            modelBuilder.Entity<Patient>()
                .HasOne(p => p.IdentityUser)
                .WithOne()
                .HasForeignKey<Patient>(p => p.IdentityUserId)
                .OnDelete(DeleteBehavior.Restrict);

            // ADDED:
            // Prevents one Identity account from being linked to multiple patients.
            modelBuilder.Entity<Patient>()
                .HasIndex(p => p.IdentityUserId)
                .IsUnique();

            // Doctor who originally created the patient account.
            modelBuilder.Entity<Patient>()
                .HasOne(p => p.CreatedByDoctor)
                .WithMany(d => d.CreatedPatients)
                .HasForeignKey(p => p.CreatedByDoctorId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Technician>()
                .HasIndex(t => t.IDNumber)
                .IsUnique();

            modelBuilder.Entity<Technician>()
                .HasIndex(t => t.EmployeeNumber)
                .IsUnique();

            modelBuilder.Entity<Technician>()
                .HasIndex(t => t.Email)
                .IsUnique();

            /* >>>>>> TestRequests / TestRequest Detail / Access / Sample <<<<<< */

            // ADDED:
            // RequestNumber must uniquely identify each laboratory test request.
            modelBuilder.Entity<TestRequest>()
                .HasIndex(tr => tr.RequestNumber)
                .IsUnique();

            // TestRequest > Doctor
            modelBuilder.Entity<TestRequest>()
                .HasOne(tr => tr.Doctor)
                .WithMany(d => d.TestRequests)
                .HasForeignKey(tr => tr.DoctorId)
                .OnDelete(DeleteBehavior.Restrict);

            // TestRequest > Patient
            modelBuilder.Entity<TestRequest>()
                .HasOne(tr => tr.Patient)
                .WithMany(p => p.TestRequests)
                .HasForeignKey(tr => tr.PatientId)
                .OnDelete(DeleteBehavior.Restrict);

            // TestRequestDetail > TestRequest
            modelBuilder.Entity<TestRequestDetail>()
                .HasOne(d => d.TestRequest)
                .WithMany(tr => tr.TestRequestDetails)
                .HasForeignKey(d => d.TestRequestId)
                .OnDelete(DeleteBehavior.Cascade);

            // TestRequestDetail > TestType
            modelBuilder.Entity<TestRequestDetail>()
                .HasOne(d => d.TestType)
                .WithMany(t => t.TestRequestDetails)
                .HasForeignKey(d => d.TestTypeId)
                .OnDelete(DeleteBehavior.Restrict);

            // TestRequestDetail > Technician
            // Technician who performs the test.
            modelBuilder.Entity<TestRequestDetail>()
                .HasOne(d => d.Technician)
                .WithMany(t => t.TestRequestDetails)
                .HasForeignKey(d => d.TechnicianId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Restrict);

            // ADDED:
            // Maps the second technician responsible for verifying the result.
            modelBuilder.Entity<TestRequestDetail>()
                .HasOne(d => d.VerifiedByTechnician)
                .WithMany()
                .HasForeignKey(d => d.VerifiedByTechnicianId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Restrict);

            // ============================================
            // CONSENT MANAGEMENT - TestRequestAccess
            // ============================================

            // UPDATED:
            // Uses the Patient.AccessGrants navigation collection.
            modelBuilder.Entity<TestRequestAccess>()
                .HasOne(a => a.Patient)
                .WithMany(p => p.AccessGrants)
                .HasForeignKey(a => a.PatientId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<TestRequestAccess>()
                .HasOne(a => a.Doctor)
                .WithMany(d => d.AccessGrants)
                .HasForeignKey(a => a.DoctorId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<TestRequestAccess>()
                .HasOne(a => a.TestRequest)
                .WithMany(tr => tr.AccessGrants)
                .HasForeignKey(a => a.TestRequestId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<TestRequestAccess>()
                .HasOne(a => a.TestRequestDetail).WithMany()
                .HasForeignKey(a => a.TestRequestDetailId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<TestRequestAccess>()
                .HasIndex(a => new { a.TestRequestDetailId, a.DoctorId }).IsUnique()
                .HasFilter("[TestRequestDetailId] IS NOT NULL");

            // ============================================
            // CONSENT MANAGEMENT - ConsentLog
            // ============================================

            // UPDATED:
            // Uses the Patient.ConsentLogs navigation collection.
            modelBuilder.Entity<ConsentLog>()
                .HasOne(l => l.Patient)
                .WithMany(p => p.ConsentLogs)
                .HasForeignKey(l => l.PatientId)
                .OnDelete(DeleteBehavior.Restrict);

            // UPDATED:
            // Uses the Doctor.ConsentLogs navigation collection.
            modelBuilder.Entity<ConsentLog>()
                .HasOne(l => l.Doctor)
                .WithMany(d => d.ConsentLogs)
                .HasForeignKey(l => l.DoctorId)
                .OnDelete(DeleteBehavior.Restrict);

            // UPDATED:
            // TestRequest is optional because a consent log may exist
            // without being linked to a specific request.
            modelBuilder.Entity<ConsentLog>()
                .HasOne(l => l.TestRequest)
                .WithMany(tr => tr.ConsentLogs)
                .HasForeignKey(l => l.TestRequestId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Restrict);

            // ============================================
            // ADDED: NOTIFICATION RELATIONSHIPS
            // ============================================

            // ADDED:
            // Notification may optionally be linked to a doctor.
            modelBuilder.Entity<Notification>()
                .HasOne(n => n.Doctor)
                .WithMany(d => d.Notifications)
                .HasForeignKey(n => n.DoctorId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Restrict);

            // ADDED:
            // Notification may optionally be linked to a patient.
            modelBuilder.Entity<Notification>()
                .HasOne(n => n.Patient)
                .WithMany(p => p.Notifications)
                .HasForeignKey(n => n.PatientId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Restrict);

            // ADDED:
            // Notification may optionally be linked to a test request.
            modelBuilder.Entity<Notification>()
                .HasOne(n => n.TestRequest)
                .WithMany(tr => tr.Notifications)
                .HasForeignKey(n => n.TestRequestId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Restrict);

            // Sample -> TestRequest
            modelBuilder.Entity<Sample>()
                .HasOne(s => s.TestRequest)
                .WithMany(tr => tr.Samples)
                .HasForeignKey(s => s.TestRequestId)
                .OnDelete(DeleteBehavior.Cascade);

            // UPDATED:
            // Technician is optional until the sample has been received.
            modelBuilder.Entity<Sample>()
                .HasOne(s => s.Technician)
                .WithMany(t => t.Samples)
                .HasForeignKey(s => s.TechnicianId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Sample>()
                .HasIndex(s => s.SampleBarcode)
                .IsUnique();

            // New requests collect one distinct sample for each requested test.
            // TestRequestDetailId remains nullable so historic sample rows remain valid.
            modelBuilder.Entity<Sample>()
                .HasOne(s => s.TestRequestDetail)
                .WithOne(d => d.Sample)
                .HasForeignKey<Sample>(s => s.TestRequestDetailId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Sample>()
                .HasIndex(s => s.TestRequestDetailId)
                .IsUnique()
                .HasFilter("[TestRequestDetailId] IS NOT NULL");

            modelBuilder.Entity<SampleType>()
                .HasIndex(st => st.SampleTypeName)
                .IsUnique();

            // SampleType > TestType
            modelBuilder.Entity<TestType>()
                .HasOne(t => t.SampleType)
                .WithMany(st => st.TestTypes)
                .HasForeignKey(t => t.SampleTypeId)
                .OnDelete(DeleteBehavior.Restrict);

            // SampleType > Sample
            modelBuilder.Entity<Sample>()
                .HasOne(s => s.SampleType)
                .WithMany(st => st.Samples)
                .HasForeignKey(s => s.SampleTypeId)
                .OnDelete(DeleteBehavior.Restrict);

            // TestReview > TestRequestDetail
            modelBuilder.Entity<TestReview>()
                .HasOne(tr => tr.TestRequestDetail)
                .WithMany(d => d.TestReviews)
                .HasForeignKey(tr => tr.TestRequestDetailId)
                .OnDelete(DeleteBehavior.Cascade);

            // TestReview > Technician
            modelBuilder.Entity<TestReview>()
                .HasOne(tr => tr.ReviewerTechnician)
                .WithMany(t => t.TestReviews)
                .HasForeignKey(tr => tr.ReviewerTechnicianId)
                .OnDelete(DeleteBehavior.Restrict);

            /* >>>>>> Patient Health History <<<<<< */

            // CategoryCondition -> Condition
            modelBuilder.Entity<Condition>()
                .HasOne(c => c.CategoryCondition)
                .WithMany(cc => cc.Conditions)
                .HasForeignKey(c => c.CategoryConditionId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<CategoryCondition>()
                .HasIndex(cc => cc.CategoryName)
                .IsUnique();

            // CategoryAllergy -> Allergy
            modelBuilder.Entity<Allergy>()
                .HasOne(a => a.CategoryAllergy)
                .WithMany(ca => ca.Allergies)
                .HasForeignKey(a => a.CategoryAllergyId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<CategoryAllergy>()
                .HasIndex(ca => ca.CategoryName)
                .IsUnique();

            // CategoryMedication -> Medication
            modelBuilder.Entity<Medication>()
                .HasOne(m => m.CategoryMedication)
                .WithMany(cm => cm.Medications)
                .HasForeignKey(m => m.CategoryMedicationId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<CategoryMedication>()
                .HasIndex(cm => cm.CategoryName)
                .IsUnique();

            // Patient <-> Allergy
            modelBuilder.Entity<PatientAllergy>()
                .HasKey(pa => new
                {
                    pa.PatientId,
                    pa.AllergyId
                });

            modelBuilder.Entity<PatientAllergy>()
                .HasOne(pa => pa.Patient)
                .WithMany(p => p.PatientAllergies)
                .HasForeignKey(pa => pa.PatientId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<PatientAllergy>()
                .HasOne(pa => pa.Allergy)
                .WithMany(a => a.PatientAllergies)
                .HasForeignKey(pa => pa.AllergyId)
                .OnDelete(DeleteBehavior.Restrict);

            // Patient <-> Medication
            modelBuilder.Entity<PatientMedication>()
                .HasKey(pm => new
                {
                    pm.PatientId,
                    pm.MedicationId
                });

            modelBuilder.Entity<PatientMedication>()
                .HasOne(pm => pm.Patient)
                .WithMany(p => p.PatientMedications)
                .HasForeignKey(pm => pm.PatientId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<PatientMedication>()
                .HasOne(pm => pm.Medication)
                .WithMany(m => m.PatientMedications)
                .HasForeignKey(pm => pm.MedicationId)
                .OnDelete(DeleteBehavior.Restrict);

            // Patient <-> Condition
            modelBuilder.Entity<PatientCondition>()
                .HasKey(pc => new
                {
                    pc.PatientId,
                    pc.ConditionId
                });

            modelBuilder.Entity<PatientCondition>()
                .HasOne(pc => pc.Patient)
                .WithMany(p => p.PatientConditions)
                .HasForeignKey(pc => pc.PatientId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<PatientCondition>()
                .HasOne(pc => pc.Condition)
                .WithMany(c => c.PatientConditions)
                .HasForeignKey(pc => pc.ConditionId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<City>()
                .HasOne(c => c.Province)
                .WithMany(p => p.Cities)
                .HasForeignKey(c => c.ProvinceId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Suburb>()
                .HasOne(s => s.City)
                .WithMany(c => c.Suburbs)
                .HasForeignKey(s => s.CityId)
                .OnDelete(DeleteBehavior.Restrict);


            // ADDED:
            // Prevents the same test type from being requested more than once
            // on the same test request.
            modelBuilder.Entity<TestRequestDetail>()
                .HasIndex(d => new
                {
                    d.TestRequestId,
                    d.TestTypeId
                })
                .IsUnique();
        }
    }
}