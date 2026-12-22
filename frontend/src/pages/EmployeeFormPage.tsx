import { useEffect, useState, FormEvent, ChangeEvent } from "react";
import { useCan, usePermissions } from "../context/PermissionsContext";
import { Link, useNavigate, useParams, useSearchParams } from "react-router-dom";
import { api } from "../api/client";
import { provinces, type AgreementDetail, type AgreementSummary, type Employee, type EmployeeSocialSecurity, type EppDelivery, type EmployeeDocument, type Person } from "../api/types";
import { digitsOnly } from "../lib/arContact";
import { todayAr } from "../lib/dates";

const INGRESO_DOC_TYPES = [
  { id: "CV", label: "📄 CV Actualizado", description: "Currículum Vitae con experiencia laboral y referencias" },
  { id: "DNI", label: "🪪 DNI (Frente y Dorso)", description: "Copia legible del Documento Nacional de Identidad" },
  { id: "CUIL", label: "📑 Constancia de CUIL", description: "Constancia oficial emitida por ANSES / AFIP" },
  { id: "AltaTemprana", label: "🏛️ Alta Temprana AFIP", description: "Constancia de registro en Mi Simplificación AFIP" },
  { id: "Preocupacional", label: "🩺 Examen Preocupacional & ART", description: "Apto médico de ingreso y exámenes periódicos de ley" },
  { id: "CargasFamilia", label: "👨‍👩‍👧 Cargas de Familia (F. 572)", description: "Declaración Jurada deducciones y asignaciones familiares" },
  { id: "DomicilioReal", label: "🏠 DDJJ Domicilio Real", description: "Declaración Jurada actualizada con factura de servicio" },
  { id: "TituloEstudios", label: "🎓 Título o Certificado de Estudios", description: "Título secundario, técnico o universitario autenticado" },
  { id: "DatosBancarios", label: "🏦 Constancia CBU / Cuenta Sueldo", description: "Comprobante de CBU / Alias para acreditación de haberes" },
  { id: "LicenciaConducir", label: "🚗 Licencia de Conducir / Habilitaciones", description: "Registro de conducir y habilitaciones técnicas operativas" }
];

const EGRESO_DOC_TYPES = [
  { id: "ReciboLiquidacionFinal", label: "🧾 Recibo Liquidación Final Firmado", description: "Recibo de haberes finales firmado conforme por el colaborador" },
  { id: "CertificadoArt80", label: "📜 Certificado de Trabajo (Art. 80 LCT)", description: "Certificado de trabajo y constancia de aportes Art. 80" },
  { id: "CertificadoAfip57", label: "📊 Certificado Remuneraciones (AFIP PS 6.2)", description: "Formulario oficial AFIP de servicios y remuneraciones históricas" },
  { id: "TelegramaRenunciaDespido", label: "✉️ Telegrama de Renuncia / Copia CD", description: "Constancia fehaciente de desvinculación laboral" }
];

/** Situaciones de revista de la guía 15 del Libro de Sueldos Digital de ARCA. */
const SITUATIONS: [number, string][] = [
  [1, "Activo"], [5, "Licencia por maternidad"], [6, "Suspensiones otras causales"], [10, "Licencia por excedencia"],
  [11, "Licencia por maternidad Down"], [12, "Licencia por vacaciones"], [13, "Licencia sin goce de haberes"], [14, "Reserva de puesto"],
  [33, "Licencia por fuerza mayor (art. 221 LCT)"], [44, "Conservación del empleo por accidente o enfermedad inculpable (art. 211 LCT)"],
  [45, "Suspensiones por causas disciplinarias"]
];

export function EmployeeFormPage() {
  const { permissions } = usePermissions();
  // Sin el permiso, el servidor no manda el dato ni lo pisa al guardar: el campo no se muestra.
  const seesSalaries = !permissions || permissions.isSuperAdmin || permissions.sensitive.salaries;
  const { id } = useParams<{ id: string }>();
  const isEditing = Boolean(id);
  const navigate = useNavigate();
  // "Cargar legajo" desde Personas: el legajo nuevo es de esa persona.
  const [searchParams] = useSearchParams();
  const personIdParam = isEditing ? null : searchParams.get("personId");
  const [person, setPerson] = useState<Person | null>(null);
  const canGiveAccess = useCan("administration", "Admin");

  const [activeTab, setActiveTab] = useState<"general" | "labor" | "banking" | "documents" | "epp">("general");
  const [loading, setLoading] = useState(false);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);

  // Form Fields
  const [fileNumber, setFileNumber] = useState("");
  const [firstName, setFirstName] = useState("");
  const [lastName, setLastName] = useState("");
  const [documentNumber, setDocumentNumber] = useState("");
  const [cuil, setCuil] = useState("");
  const [birthDate, setBirthDate] = useState("");
  const [gender, setGender] = useState("M");
  const [nationality, setNationality] = useState("Argentina");
  const [civilStatus, setCivilStatus] = useState("Soltero/a");

  const [address, setAddress] = useState("");
  const [city, setCity] = useState("San Lorenzo");
  const [province, setProvince] = useState("SantaFe");
  const [postalCode, setPostalCode] = useState("2200");
  const [phone, setPhone] = useState("");
  const [email, setEmail] = useState("");
  const [emergencyContactName, setEmergencyContactName] = useState("");
  const [emergencyContactPhone, setEmergencyContactPhone] = useState("");

  const [hireDate, setHireDate] = useState(todayAr());
  const [seniorityRecognitionDate, setSeniorityRecognitionDate] = useState("");
  const [terminationDate, setTerminationDate] = useState("");
  const [contractType, setContractType] = useState<number>(0);
  const [jobTitle, setJobTitle] = useState("Técnico Especialista");
  const [department, setDepartment] = useState("Técnica");
  const [costCenter, setCostCenter] = useState("Operaciones");
  const [workplaceLocation, setWorkplaceLocation] = useState("Planta Central");
  const [unionCct, setUnionCct] = useState("Comercio 130/75");
  const [unionCategory, setUnionCategory] = useState("Administrativo A");
  const [social, setSocial] = useState<EmployeeSocialSecurity>({
    isUnionMember: false, socialSecuritySituation: 1, socialSecurityCondition: 1, socialSecurityActivity: null,
    contractModalityCode: 8, casualtyCode: 0, localityCode: null, healthInsuranceCode: null, healthInsuranceAdherents: 0,
    hasSpouse: false, childrenCount: 0, partTime: false, weeklyHours: null,
    agreementId: null, agreementCategoryId: null, agreementZone: null, agreementFlags: null
  });
  const [agreements, setAgreements] = useState<AgreementSummary[]>([]);
  const [agreementDetail, setAgreementDetail] = useState<AgreementDetail | null>(null);
  useEffect(() => {
    if (!seesSalaries) return;
    api.listAgreements().then(setAgreements).catch(() => setAgreements([]));
  }, [seesSalaries]);
  useEffect(() => {
    if (!seesSalaries || !social.agreementId) { setAgreementDetail(null); return; }
    api.getAgreement(social.agreementId).then(setAgreementDetail).catch(() => setAgreementDetail(null));
  }, [seesSalaries, social.agreementId]);
  const setSs = <K extends keyof EmployeeSocialSecurity>(key: K, value: EmployeeSocialSecurity[K]) => setSocial((s) => ({ ...s, [key]: value }));
  const [healthInsurance, setHealthInsurance] = useState("OSECAC");
  const [baseSalary, setBaseSalary] = useState<number>(750000);
  const [hourlyRate, setHourlyRate] = useState<number>(0);
  const [status, setStatus] = useState<number>(0);
  const [savedStatus, setSavedStatus] = useState<number>(0);
  const [photoPath, setPhotoPath] = useState<string | null>(null);
  const [notes, setNotes] = useState("");

  const [bankName, setBankName] = useState("Banco de la Nación Argentina");
  const [cbu, setCbu] = useState("");
  const [bankAlias, setBankAlias] = useState("");

  // Documents State
  const [documents, setDocuments] = useState<EmployeeDocument[]>([]);
  const [uploadingDocType, setUploadingDocType] = useState<string | null>(null);

  // EPP Sublist
  const [eppList, setEppList] = useState<EppDelivery[]>([]);
  const [showAddEppModal, setShowAddEppModal] = useState(false);
  const [newEppItem, setNewEppItem] = useState("");
  const [newEppBrand, setNewEppBrand] = useState("");
  const [newEppCert, setNewEppCert] = useState("");
  const [newEppQty, setNewEppQty] = useState(1);

  useEffect(() => {
    if (isEditing && id) {
      loadEmployee(id);
    } else {
      setFileNumber(`LEG-${Math.floor(100 + Math.random() * 900)}`);
      if (personIdParam) {
        api.getPerson(personIdParam).then((p) => {
          setPerson(p);
          setFirstName(p.firstName);
          setLastName(p.lastName);
          setDocumentNumber(p.documentNumber);
          setCuil(p.cuil);
          setEmail(p.email);
          setPhone(p.phone);
        }).catch(() => setPerson(null));
      }
    }
  }, [id, isEditing, personIdParam]);

  const loadEmployee = async (empId: string) => {
    try {
      setLoading(true);
      const emp = await api.getEmployee(empId);
      setFileNumber(emp.fileNumber);
      setFirstName(emp.firstName);
      setLastName(emp.lastName);
      setDocumentNumber(emp.documentNumber);
      setCuil(emp.cuil);
      if (emp.birthDate) setBirthDate(new Date(emp.birthDate).toISOString().split("T")[0]);
      setGender(emp.gender);
      setNationality(emp.nationality);
      setCivilStatus(emp.civilStatus);
      setAddress(emp.address);
      setCity(emp.city);
      setProvince(emp.province);
      setPostalCode(emp.postalCode);
      setPhone(emp.phone);
      setEmail(emp.email);
      setEmergencyContactName(emp.emergencyContactName || "");
      setEmergencyContactPhone(emp.emergencyContactPhone || "");

      if (emp.hireDate) setHireDate(new Date(emp.hireDate).toISOString().split("T")[0]);
      if (emp.seniorityRecognitionDate) setSeniorityRecognitionDate(new Date(emp.seniorityRecognitionDate).toISOString().split("T")[0]);
      if (emp.terminationDate) setTerminationDate(new Date(emp.terminationDate).toISOString().split("T")[0]);
      setContractType(emp.contractType);
      setJobTitle(emp.jobTitle);
      setDepartment(emp.department);
      setCostCenter(emp.costCenter);
      setWorkplaceLocation(emp.workplaceLocation);
      setUnionCct(emp.unionCct);
      setUnionCategory(emp.unionCategory);
      setSocial({
        isUnionMember: emp.isUnionMember, socialSecuritySituation: emp.socialSecuritySituation, socialSecurityCondition: emp.socialSecurityCondition,
        socialSecurityActivity: emp.socialSecurityActivity, contractModalityCode: emp.contractModalityCode, casualtyCode: emp.casualtyCode,
        localityCode: emp.localityCode, healthInsuranceCode: emp.healthInsuranceCode, healthInsuranceAdherents: emp.healthInsuranceAdherents,
        hasSpouse: emp.hasSpouse, childrenCount: emp.childrenCount, partTime: emp.partTime, weeklyHours: emp.weeklyHours,
        agreementId: emp.agreementId, agreementCategoryId: emp.agreementCategoryId, agreementZone: emp.agreementZone, agreementFlags: emp.agreementFlags
      });
      setHealthInsurance(emp.healthInsurance);
      setBaseSalary(emp.baseSalary ?? 0);
      setHourlyRate(emp.hourlyRate ?? 0);
      setStatus(emp.status);
      setSavedStatus(emp.status);
      if (emp.personId) api.getPerson(emp.personId).then(setPerson).catch(() => setPerson(null));
      setPhotoPath(emp.photoPath || null);
      setNotes(emp.notes || "");

      setBankName(emp.bankName);
      setCbu(emp.cbu);
      setBankAlias(emp.bankAlias);

      const [epps, docs] = await Promise.all([
        api.listEmployeeEpps(empId).catch(() => []),
        api.listEmployeeDocuments(empId).catch(() => [])
      ]);
      setEppList(epps);
      setDocuments(docs);
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : "Error al cargar colaborador");
    } finally {
      setLoading(false);
    }
  };

  const handlePhotoUpload = (e: ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    if (!file) return;
    const reader = new FileReader();
    reader.onload = () => {
      setPhotoPath(reader.result as string);
    };
    reader.readAsDataURL(file);
  };

  const handleSaveEmployee = async (e: FormEvent) => {
    e.preventDefault();
    if (!firstName.trim() || !lastName.trim() || !cuil.trim()) {
      setError("Completá Nombre, Apellido y CUIL.");
      return;
    }

    try {
      setSaving(true);
      setError(null);

      const payload: Partial<Employee> = {
        fileNumber: fileNumber.trim(),
        firstName: firstName.trim(),
        lastName: lastName.trim(),
        documentNumber: documentNumber.trim() || digitsOnly(cuil).substring(2, 10),
        cuil: digitsOnly(cuil),
        birthDate: birthDate ? new Date(birthDate).toISOString() : null,
        gender,
        nationality,
        civilStatus,
        address: address.trim(),
        city: city.trim(),
        province,
        postalCode: postalCode.trim(),
        phone: phone.trim(),
        email: email.trim(),
        emergencyContactName: emergencyContactName.trim() || null,
        emergencyContactPhone: emergencyContactPhone.trim() || null,
        hireDate: new Date(hireDate).toISOString(),
        seniorityRecognitionDate: seniorityRecognitionDate ? new Date(seniorityRecognitionDate).toISOString() : null,
        terminationDate: terminationDate ? new Date(terminationDate).toISOString() : null,
        contractType,
        jobTitle: jobTitle.trim(),
        department: department.trim(),
        costCenter: costCenter.trim(),
        workplaceLocation: workplaceLocation.trim(),
        unionCct: unionCct.trim(),
        unionCategory: unionCategory.trim(),
        ...social,
        healthInsurance: healthInsurance.trim(),
        baseSalary: Number(baseSalary) || 0,
        hourlyRate: Number(hourlyRate) || 0,
        bankName: bankName.trim(),
        cbu: cbu.trim(),
        bankAlias: bankAlias.trim(),
        status,
        photoPath,
        notes: notes.trim() || null
      };

      if (isEditing && id) {
        await api.updateEmployee(id, payload);
        // Baja de alguien que entra al sistema: se ofrece cortarle el acceso (no se hace solo).
        if (status === 2 && savedStatus !== 2 && person?.user?.isActive) {
          if (canGiveAccess) {
            if (window.confirm(`${firstName} ${lastName} sigue pudiendo entrar al sistema (${person.user.email}).\n\n¿Desactivar también su acceso?`)) {
              await api.deactivatePersonAccess(person.id);
            }
          } else {
            window.alert(`${firstName} ${lastName} sigue pudiendo entrar al sistema (${person.user.email}). Avisale a quien administra los usuarios: lo va a ver en "Mis avisos".`);
          }
        }
        navigate("/rrhh/empleados");
      } else {
        const created = await api.createEmployee(payload, personIdParam ?? undefined);
        navigate(`/rrhh/empleados/${created.id}`);
      }
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : "Error al guardar colaborador");
    } finally {
      setSaving(false);
    }
  };

  // Upload PDF / Document File
  const handleFileUpload = async (docType: string, category: "Ingreso" | "Egreso", e: ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    if (!file || !id) return;

    try {
      setUploadingDocType(docType);
      setError(null);

      const reader = new FileReader();
      reader.onload = async () => {
        const base64 = reader.result as string;
        const existing = documents.find((d) => d.documentType === docType);

        if (existing) {
          await api.updateEmployeeDocument(existing.id, {
            ...existing,
            fileName: file.name,
            fileUrl: base64,
            status: "Presentado",
            uploadedAtUtc: new Date().toISOString()
          });
        } else {
          await api.createEmployeeDocument(id, {
            documentType: docType,
            category,
            fileName: file.name,
            fileUrl: base64,
            status: "Presentado",
            uploadedAtUtc: new Date().toISOString()
          });
        }

        const updatedDocs = await api.listEmployeeDocuments(id);
        setDocuments(updatedDocs);
        setUploadingDocType(null);
      };

      reader.readAsDataURL(file);
    } catch (err: any) {
      setError(err?.message || "Error al subir archivo");
      setUploadingDocType(null);
    }
  };

  const handleViewDoc = (doc: EmployeeDocument) => {
    if (!doc.fileUrl) {
      alert("No hay archivo cargado para este documento.");
      return;
    }
    const win = window.open();
    if (win) {
      if (doc.fileUrl.startsWith("data:")) {
        win.document.write(
          `<iframe src="${doc.fileUrl}" frameborder="0" style="border:0; top:0px; left:0px; bottom:0px; right:0px; width:100%; height:100%;" allowfullscreen></iframe>`
        );
        win.document.title = doc.fileName || doc.documentType;
      } else {
        win.location.href = doc.fileUrl;
      }
    }
  };

  const handleDownloadDoc = (doc: EmployeeDocument) => {
    if (!doc.fileUrl) {
      alert("No hay archivo para descargar.");
      return;
    }
    const a = document.createElement("a");
    a.href = doc.fileUrl;
    a.download = doc.fileName || `${doc.documentType}.pdf`;
    document.body.appendChild(a);
    a.click();
    document.body.removeChild(a);
  };

  const handleDeleteDoc = async (doc: EmployeeDocument) => {
    if (!window.confirm(`¿Quitar el archivo adjunto de "${doc.fileName || doc.documentType}"?`)) return;
    try {
      if (id) {
        await api.updateEmployeeDocument(doc.id, {
          ...doc,
          fileUrl: null,
          fileName: "",
          status: "Pendiente"
        });
        const updatedDocs = await api.listEmployeeDocuments(id);
        setDocuments(updatedDocs);
      }
    } catch (err: any) {
      setError(err?.message || "Error al quitar archivo.");
    }
  };

  const handleAddEpp = async (e: FormEvent) => {
    e.preventDefault();
    if (!id || !newEppItem.trim()) return;

    try {
      await api.createEppDelivery({
        employeeId: id,
        itemName: newEppItem.trim(),
        brandModel: newEppBrand.trim() || undefined,
        certificateNumber: newEppCert.trim() || undefined,
        quantity: Number(newEppQty) || 1,
        deliveryDateUtc: new Date().toISOString()
      });
      setShowAddEppModal(false);
      setNewEppItem("");
      setNewEppBrand("");
      setNewEppCert("");
      setNewEppQty(1);
      const epps = await api.listEmployeeEpps(id);
      setEppList(epps);
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : "Error al entregar EPP");
    }
  };

  if (loading) {
    return (
      <div className="page-wide t-center" style={{ padding: 40 }}>
        <p className="muted">Cargando ficha del colaborador...</p>
      </div>
    );
  }

  const docMap = new Map(documents.map((d) => [d.documentType, d]));
  const ingresoPresented = INGRESO_DOC_TYPES.filter((d) => {
    const doc = docMap.get(d.id);
    return doc?.status === "Presentado" || Boolean(doc?.fileUrl);
  }).length;
  const egresoPresented = EGRESO_DOC_TYPES.filter((d) => {
    const doc = docMap.get(d.id);
    return doc?.status === "Presentado" || Boolean(doc?.fileUrl);
  }).length;

  return (
    <div className="page-wide stack" style={{ gap: 20, paddingBottom: 60 }}>
      {/* Header */}
      <div className="page-head" style={{ display: "flex", justifyContent: "space-between", alignItems: "center" }}>
        <div>
          <div className="t-small muted" style={{ display: "flex", alignItems: "center", gap: 8, marginBottom: 6 }}>
            <Link className="muted" to="/rrhh" style={{ textDecoration: "none" }}>
              RRHH
            </Link>
            <span>›</span>
            <Link className="muted" to="/rrhh/empleados" style={{ textDecoration: "none" }}>
              Colaboradores
            </Link>
            <span>›</span>
            <span className="t-strong">{isEditing ? `${lastName}, ${firstName}` : "Nuevo Colaborador"}</span>
          </div>
          <h1 style={{ margin: 0 }}>{isEditing ? `👤 ${lastName}, ${firstName} (${fileNumber})` : "👤 Nuevo Colaborador"}</h1>
          <p className="muted" style={{ margin: "4px 0 0 0" }}>
            Ficha laboral completa, legajo digital con adjuntos PDF, datos previsionales y asignación de EPP
          </p>
        </div>

        <div className="row" style={{ gap: 10 }}>
          <button type="button" className="btn btn-outline" onClick={() => navigate("/rrhh/empleados")}>
            ← Volver a Colaboradores
          </button>
          <button
            type="button"
            className="btn"
            onClick={handleSaveEmployee}
            disabled={saving}
          >
            {saving ? "Guardando..." : "💾 Guardar Colaborador"}
          </button>
        </div>
      </div>

      {error && <div className="alert">{error}</div>}

      {/* Acceso al sistema: la misma persona puede tener usuario. */}
      {person && (
        <div className="card pad row" style={{ gap: 12, alignItems: "center", flexWrap: "wrap" }}>
          <strong>🔑 Acceso al sistema</strong>
          {person.user ? (
            <span className="t-small">
              {person.user.email} · <span className={`badge ${person.user.isActive ? "ok" : "off"}`}>{person.user.isActive ? "Activo" : "Inactivo"}</span>
              {person.user.lastLoginUtc && <> · último ingreso {new Date(person.user.lastLoginUtc).toLocaleString("es-AR")}</>}
            </span>
          ) : (
            <span className="muted t-small">No entra al sistema.</span>
          )}
          {canGiveAccess && (
            <Link className="btn btn-outline compact" to={person.user ? `/configuracion/usuarios?usuario=${person.user.id}` : `/configuracion/usuarios?persona=${person.id}`}>
              {person.user ? "Ver permisos" : "Darle acceso"}
            </Link>
          )}
          {!isEditing && <span className="muted t-small">Legajo nuevo para {person.displayName}.</span>}
        </div>
      )}

      {/* Tabs */}
      <div className="tab-row">
        <button
          type="button"
          className={`tab-btn ${activeTab === "general" ? "active" : ""}`}
          onClick={() => setActiveTab("general")}
        >
          👤 1. Datos Personales
        </button>
        <button
          type="button"
          className={`tab-btn ${activeTab === "labor" ? "active" : ""}`}
          onClick={() => setActiveTab("labor")}
        >
          💼 2. Contrato & Convenio
        </button>
        <button
          type="button"
          className={`tab-btn ${activeTab === "banking" ? "active" : ""}`}
          onClick={() => setActiveTab("banking")}
        >
          🏦 3. Datos Bancarios
        </button>
        <button
          type="button"
          className={`tab-btn ${activeTab === "documents" ? "active" : ""}`}
          onClick={() => setActiveTab("documents")}
        >
          📂 4. Legajo Digital ({ingresoPresented}/{INGRESO_DOC_TYPES.length} PDF)
        </button>
        <button
          type="button"
          className={`tab-btn ${activeTab === "epp" ? "active" : ""}`}
          onClick={() => setActiveTab("epp")}
        >
          🛡️ 5. Entrega de EPP ({eppList.length})
        </button>
      </div>

      {/* TAB 1: DATOS PERSONALES */}
      {activeTab === "general" && (
        <div className="card pad stack" style={{ gap: 20, borderLeft: "5px solid #ec4899" }}>
          <h2 style={{ margin: 0 }}>👤 Identificación & Datos de Contacto</h2>

          <div className="row" style={{ gap: 24, alignItems: "center" }}>
            <div style={{ width: 100, height: 100, borderRadius: "50%", background: "var(--lc-surface-sunken)", border: "2px dashed var(--lc-line-2)", display: "flex", alignItems: "center", justifyContent: "center", overflow: "hidden", position: "relative" }}>
              {photoPath ? (
                <img src={photoPath} alt="Avatar" style={{ width: "100%", height: "100%", objectFit: "cover" }} />
              ) : (
                <span className="t-xl">👤</span>
              )}
            </div>
            <div>
              <label className="btn btn-outline compact" style={{ cursor: "pointer" }}>
                📷 Subir Foto de Perfil
                <input type="file" accept="image/*" onChange={handlePhotoUpload} style={{ display: "none" }} />
              </label>
              <div className="muted t-small" style={{ marginTop: 4 }}>Formatos PNG, JPG hasta 2MB</div>
            </div>
          </div>

          <div className="grid-3">
            <label>
              Legajo N° *
              <input required value={fileNumber} onChange={(e) => setFileNumber(e.target.value)} />
            </label>
            <label>
              Nombre(s) *
              <input required value={firstName} onChange={(e) => setFirstName(e.target.value)} />
            </label>
            <label>
              Apellido(s) *
              <input required value={lastName} onChange={(e) => setLastName(e.target.value)} />
            </label>
          </div>

          <div className="grid-3">
            <label>
              DNI / Documento *
              <input required value={documentNumber} onChange={(e) => setDocumentNumber(e.target.value)} />
            </label>
            <label>
              CUIL * (11 dígitos)
              <input required value={cuil} onChange={(e) => setCuil(e.target.value)} placeholder="20-12345678-9" />
            </label>
            <label>
              Fecha de Nacimiento
              <input type="date" value={birthDate} onChange={(e) => setBirthDate(e.target.value)} />
            </label>
          </div>

          <div className="grid-3">
            <label>
              Género
              <select value={gender} onChange={(e) => setGender(e.target.value)}>
                <option value="M">Masculino</option>
                <option value="F">Femenino</option>
                <option value="X">No Binario / Otro</option>
              </select>
            </label>
            <label>
              Nacionalidad
              <input value={nationality} onChange={(e) => setNationality(e.target.value)} />
            </label>
            <label>
              Estado Civil
              <select value={civilStatus} onChange={(e) => setCivilStatus(e.target.value)}>
                <option value="Soltero/a">Soltero/a</option>
                <option value="Casado/a">Casado/a</option>
                <option value="Unión Convivencial">Unión Convivencial</option>
                <option value="Divorciado/a">Divorciado/a</option>
                <option value="Viudo/a">Viudo/a</option>
              </select>
            </label>
          </div>

          <div className="grid-3">
            <label>
              Domicilio Real (Calle y N°)
              <input value={address} onChange={(e) => setAddress(e.target.value)} placeholder="Ej: San Martín 1234" />
            </label>
            <label>
              Ciudad
              <input value={city} onChange={(e) => setCity(e.target.value)} />
            </label>
            <label>
              Provincia
              <select value={province} onChange={(e) => setProvince(e.target.value)}>
                {provinces.map((p) => (
                  <option key={p} value={p}>
                    {p}
                  </option>
                ))}
              </select>
            </label>
          </div>

          <div className="grid-2">
            <label>
              Teléfono / WhatsApp
              <input value={phone} onChange={(e) => setPhone(e.target.value)} placeholder="+54 9 341 555-1234" />
            </label>
            <label>
              Email Personal / Corporativo
              <input type="email" value={email} onChange={(e) => setEmail(e.target.value)} placeholder="empleado@lealcontrol.com" />
            </label>
          </div>

          <div className="grid-2">
            <label>
              Contacto de Emergencia (Nombre)
              <input value={emergencyContactName} onChange={(e) => setEmergencyContactName(e.target.value)} placeholder="Ej: María Gómez (Cónyuge)" />
            </label>
            <label>
              Teléfono de Emergencia
              <input value={emergencyContactPhone} onChange={(e) => setEmergencyContactPhone(e.target.value)} placeholder="+54 9 341 555-9876" />
            </label>
          </div>
        </div>
      )}

      {/* TAB 2: CONTRATO & CONVENIO */}
      {activeTab === "labor" && (
        <div className="card pad stack" style={{ gap: 20, borderLeft: "5px solid var(--lc-info)" }}>
          <h2 style={{ margin: 0 }}>💼 Relación Laboral & Previsional</h2>

          <div className="grid-3">
            <label>
              Fecha de Ingreso *
              <input type="date" required value={hireDate} onChange={(e) => setHireDate(e.target.value)} />
            </label>
            <label>
              Reconocimiento de Antigüedad
              <input type="date" value={seniorityRecognitionDate} onChange={(e) => setSeniorityRecognitionDate(e.target.value)} />
            </label>
            <label>
              Fecha de Egreso / Baja
              <input type="date" value={terminationDate} onChange={(e) => setTerminationDate(e.target.value)} />
            </label>
          </div>

          <div className="grid-3">
            <label>
              Tipo de Contrato *
              <select value={contractType} onChange={(e) => setContractType(Number(e.target.value))}>
                <option value={0}>Tiempo Indeterminado</option>
                <option value={1}>Plazo Fijo</option>
                <option value={2}>Eventual</option>
                <option value={3}>Período de Prueba</option>
                <option value={4}>Pasantía</option>
              </select>
            </label>
            <label>
              Puesto / Cargo *
              <input required value={jobTitle} onChange={(e) => setJobTitle(e.target.value)} />
            </label>
            <label>
              Departamento / Área *
              <select value={department} onChange={(e) => setDepartment(e.target.value)}>
                <option value="Dirección & Gerencia">Dirección & Gerencia</option>
                <option value="Metrología & Calidad">Metrología & Calidad</option>
                <option value="Taller & Laboratorio">Taller & Laboratorio</option>
                <option value="Ventas & CRM">Ventas & CRM</option>
                <option value="Logística & Flota">Logística & Flota</option>
                <option value="Administración & Finanzas">Administración & Finanzas</option>
              </select>
            </label>
          </div>

          <div className="grid-3">
            <label>
              Convenio Colectivo (CCT)
              <input value={unionCct} onChange={(e) => setUnionCct(e.target.value)} placeholder="Comercio 130/75, UOM, etc." />
            </label>
            <label>
              Categoría Profesional
              <input value={unionCategory} onChange={(e) => setUnionCategory(e.target.value)} placeholder="Administrativo A, Técnico Principal" />
            </label>
            <label>
              Obra Social
              <input value={healthInsurance} onChange={(e) => setHealthInsurance(e.target.value)} placeholder="OSECAC, OSDE, Swiss Medical" />
            </label>
          </div>

          <div className="grid-3">
            {seesSalaries && <label>
              Sueldo Básico Mensual ($ ARS) *
              <input
                type="number"
                step="0.01"
                min="0"
                required
                value={baseSalary}
                onChange={(e) => setBaseSalary(Number(e.target.value))}
              />
            </label>}
            {seesSalaries && <label>
              Valor Hora ($ ARS)
              <input
                type="number"
                step="0.01"
                min="0"
                value={hourlyRate}
                onChange={(e) => setHourlyRate(Number(e.target.value))}
              />
            </label>}
            <label>
              Estado Laboral *
              <select value={status} onChange={(e) => setStatus(Number(e.target.value))}>
                <option value={0}>✓ Activo</option>
                <option value={1}>Licencia / Suspensión</option>
                <option value={2}>Egresado / Baja</option>
              </select>
            </label>
          </div>

          {seesSalaries && (
            <>
              <h3 style={{ margin: "8px 0 0" }}>📜 Convenio colectivo</h3>
              <p className="muted t-small" style={{ margin: 0 }}>
                Con convenio, el básico sale de la escala de la categoría y la zona. Sin convenio, rige el sueldo básico pactado de arriba.
                Los convenios se cargan en <Link to="/rrhh/convenios">RRHH → Convenios colectivos</Link>.
              </p>
              <div className="grid-3">
                <label>
                  Convenio
                  <select value={social.agreementId ?? ""} onChange={(e) => setSocial((s) => ({ ...s, agreementId: e.target.value || null, agreementCategoryId: null, agreementZone: null }))}>
                    <option value="">Fuera de convenio</option>
                    {agreements.map((a) => <option key={a.id} value={a.id}>{a.union} {a.code} — {a.name}</option>)}
                  </select>
                </label>
                {agreementDetail && (
                  <label>
                    Categoría
                    <select value={social.agreementCategoryId ?? ""} onChange={(e) => setSs("agreementCategoryId", e.target.value || null)} required>
                      <option value="">Elegí…</option>
                      {agreementDetail.categories.map((c) => <option key={c.id} value={c.id}>{c.group ? `${c.group} · ` : ""}{c.name}</option>)}
                    </select>
                  </label>
                )}
                {agreementDetail?.agreement.zones && (
                  <label>
                    Zona
                    <select value={social.agreementZone ?? ""} onChange={(e) => setSs("agreementZone", e.target.value || null)} required>
                      <option value="">Elegí…</option>
                      {agreementDetail.agreement.zones.split(",").map((z) => <option key={z} value={z}>{z}</option>)}
                    </select>
                  </label>
                )}
              </div>
              {agreementDetail && (() => {
                const flags = [...new Set(agreementDetail.rules.map((r) => r.requiresFlag).filter((f): f is string => !!f && f !== "asistencia-perfecta"))];
                const current = (social.agreementFlags ?? "").split(",").filter(Boolean);
                return flags.length > 0 && (
                  <div className="row" style={{ gap: 16, flexWrap: "wrap" }}>
                    <span className="muted t-small">Adicionales que dependen del colaborador:</span>
                    {flags.map((f) => (
                      <label key={f} style={{ flexDirection: "row", alignItems: "center", gap: 6 }}>
                        <input type="checkbox" checked={current.includes(f)} onChange={(e) => {
                          const next = e.target.checked ? [...current, f] : current.filter((x) => x !== f);
                          setSs("agreementFlags", next.length ? next.join(",") : null);
                        }} />
                        {agreementDetail.rules.find((r) => r.requiresFlag === f)?.name ?? f}
                      </label>
                    ))}
                  </div>
                );
              })()}
            </>
          )}

          <h3 style={{ margin: "8px 0 0" }}>🏛️ Seguridad social (ARCA)</h3>
          <p className="muted t-small" style={{ margin: 0 }}>
            Códigos de las tablas de ARCA (SICOSS / Declaración en línea) que se informan en el Libro de Sueldos Digital y el F.931.
          </p>
          <div className="grid-3">
            <label>
              Situación de revista
              <select value={social.socialSecuritySituation} onChange={(e) => setSs("socialSecuritySituation", Number(e.target.value))}>
                {SITUATIONS.map(([code, label]) => <option key={code} value={code}>{code} — {label}</option>)}
                {!SITUATIONS.some(([code]) => code === social.socialSecuritySituation) && <option value={social.socialSecuritySituation}>{social.socialSecuritySituation}</option>}
              </select>
            </label>
            <label>
              Condición
              <select value={social.socialSecurityCondition} onChange={(e) => setSs("socialSecurityCondition", Number(e.target.value))}>
                <option value={1}>1 — Servicios comunes, mayor de 18 años</option>
                <option value={2}>2 — Jubilado</option>
                {![1, 2].includes(social.socialSecurityCondition) && <option value={social.socialSecurityCondition}>{social.socialSecurityCondition}</option>}
              </select>
            </label>
            <label>
              Modalidad de contratación (código)
              <input type="number" min={0} max={999} value={social.contractModalityCode} onChange={(e) => setSs("contractModalityCode", Number(e.target.value))} />
              <span className="muted t-small">8 = a tiempo completo indeterminado; 102 = eventual.</span>
            </label>
            <label>
              Actividad (código)
              <input type="number" min={0} max={999} value={social.socialSecurityActivity ?? ""} placeholder="La de la empresa"
                onChange={(e) => setSs("socialSecurityActivity", e.target.value === "" ? null : Number(e.target.value))} />
            </label>
            <label>
              Código de siniestrado (LRT)
              <input type="number" min={0} max={99} value={social.casualtyCode} onChange={(e) => setSs("casualtyCode", Number(e.target.value))} />
            </label>
            <label>
              Localidad (código ARCA)
              <input value={social.localityCode ?? ""} onChange={(e) => setSs("localityCode", e.target.value || null)} />
            </label>
            <label>
              Obra social (código RNOS)
              <input inputMode="numeric" maxLength={6} value={social.healthInsuranceCode ?? ""} placeholder="6 dígitos"
                onChange={(e) => setSs("healthInsuranceCode", e.target.value || null)} />
            </label>
            <label>
              Adherentes de obra social
              <input type="number" min={0} max={99} value={social.healthInsuranceAdherents} onChange={(e) => setSs("healthInsuranceAdherents", Number(e.target.value))} />
            </label>
            <label>
              Hijos a cargo
              <input type="number" min={0} max={30} value={social.childrenCount} onChange={(e) => setSs("childrenCount", Number(e.target.value))} />
            </label>
          </div>
          <div className="row" style={{ gap: 20, flexWrap: "wrap" }}>
            <label style={{ flexDirection: "row", alignItems: "center", gap: 8 }}>
              <input type="checkbox" checked={social.isUnionMember} onChange={(e) => setSs("isUnionMember", e.target.checked)} />
              Afiliado al sindicato
            </label>
            <label style={{ flexDirection: "row", alignItems: "center", gap: 8 }}>
              <input type="checkbox" checked={social.hasSpouse} onChange={(e) => setSs("hasSpouse", e.target.checked)} />
              Cónyuge a cargo
            </label>
            <label style={{ flexDirection: "row", alignItems: "center", gap: 8 }}>
              <input type="checkbox" checked={social.partTime} onChange={(e) => setSs("partTime", e.target.checked)} />
              Jornada parcial
            </label>
            {social.partTime && (
              <label style={{ maxWidth: 180 }}>
                Horas semanales
                <input type="number" min={1} max={47} step="0.5" value={social.weeklyHours ?? ""} onChange={(e) => setSs("weeklyHours", e.target.value === "" ? null : Number(e.target.value))} />
              </label>
            )}
          </div>
        </div>
      )}

      {/* TAB 3: DATOS BANCARIOS */}
      {activeTab === "banking" && (
        <div className="card pad stack" style={{ gap: 20, borderLeft: "5px solid var(--lc-ok)" }}>
          <h2 style={{ margin: 0 }}>🏦 Acreditación de Haberes (CBU / Cuenta Sueldo)</h2>

          <div className="grid-3">
            <label>
              Banco Emisor
              <input value={bankName} onChange={(e) => setBankName(e.target.value)} placeholder="Banco Nación, Banco Galicia, etc." />
            </label>
            <label>
              CBU (22 dígitos numéricos)
              <input value={cbu} onChange={(e) => setCbu(e.target.value)} placeholder="0110000000000000000000" maxLength={22} />
            </label>
            <label>
              Alias Bancario
              <input value={bankAlias} onChange={(e) => setBankAlias(e.target.value)} placeholder="LEAL.EMPLEADO.SUELDO" />
            </label>
          </div>
        </div>
      )}

      {/* TAB 4: LEGAJO DIGITAL & DOCUMENTACIÓN (SUBIDA, VISTA Y DESCARGA DE PDF) */}
      {activeTab === "documents" && (
        <div className="stack" style={{ gap: 20 }}>
          {!isEditing && (
            <div className="alert">
              💡 Guardá primero los datos principales del colaborador para habilitar la subida directa de archivos PDF al legajo digital.
            </div>
          )}

          {/* Documentación Activa & Ingreso */}
          <div className="card pad stack" style={{ gap: 16, borderLeft: "5px solid var(--lc-violet)" }}>
            <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center" }}>
              <div>
                <h2 style={{ margin: 0 }}>📂 Documentación Activa & de Ingreso</h2>
                <p className="muted t-small" style={{ margin: "4px 0 0 0" }}>
                  Checklist obligatorio de legajo digital con adjuntos PDF conforme normativas laborales y de ART
                </p>
              </div>
              <span className="badge ok t-small" style={{ padding: "6px 12px" }}>
                Cumplimiento: {ingresoPresented} / {INGRESO_DOC_TYPES.length} ({Math.round((ingresoPresented / INGRESO_DOC_TYPES.length) * 100)}%)
              </span>
            </div>

            <div className="table-wrap">
              <table className="table">
                <thead>
                  <tr>
                    <th style={{ width: 240 }}>Documento Requerido</th>
                    <th>Detalle & Archivo Adjunto</th>
                    <th className="t-center" style={{ width: 110 }}>Estado</th>
                    <th className="t-right" style={{ width: 230 }}>Gestión Documental</th>
                  </tr>
                </thead>
                <tbody>
                  {INGRESO_DOC_TYPES.map((doc) => {
                    const existing = docMap.get(doc.id);
                    const hasFile = Boolean(existing?.fileUrl);
                    const isPresented = existing?.status === "Presentado" || hasFile;
                    const isUploading = uploadingDocType === doc.id;

                    return (
                      <tr key={doc.id}>
                        <td>
                          <strong>{doc.label}</strong>
                          <div className="muted t-small" style={{ marginTop: 2 }}>{doc.description}</div>
                        </td>
                        <td>
                          {hasFile ? (
                            <div style={{ display: "flex", alignItems: "center", gap: 6 }}>
                              <span>📑</span>
                              <div>
                                <strong className="t-small" style={{ display: "block" }}>
                                  {existing?.fileName || `${doc.id}.pdf`}
                                </strong>
                                <span className="muted t-small">
                                  Subido: {existing?.uploadedAtUtc ? new Date(existing.uploadedAtUtc).toLocaleDateString("es-AR") : "Reciente"}
                                </span>
                              </div>
                            </div>
                          ) : (
                            <span className="muted t-small" style={{ fontStyle: "italic" }}>
                              Sin archivo PDF adjunto
                            </span>
                          )}
                        </td>
                        <td className="t-center">
                          <span className={`badge ${isPresented ? "ok" : "error"}`} style={{ fontSize: "0.72rem" }}>
                            {isPresented ? "✓ Presentado" : "Pendiente"}
                          </span>
                        </td>
                        <td className="t-right">
                          <div className="row" style={{ justifyContent: "flex-end", gap: 6 }}>
                            {hasFile && existing && (
                              <>
                                <button
                                  type="button"
                                  className="btn ghost compact"
                                  title="Ver documento en nueva pestaña"
                                  onClick={() => handleViewDoc(existing)}
                                >
                                  👁️ Ver
                                </button>
                                <button
                                  type="button"
                                  className="btn ghost compact"
                                  title="Descargar archivo PDF"
                                  onClick={() => handleDownloadDoc(existing)}
                                >
                                  ⬇️ Descargar
                                </button>
                              </>
                            )}

                            {isEditing ? (
                              <label
                                className={`btn compact ${hasFile ? "btn-outline" : ""}`}
                                style={{
                                  fontSize: "0.75rem",
                                  padding: "4px 10px",
                                  cursor: "pointer",
                                  background: hasFile ? undefined: "linear-gradient(135deg, var(--lc-violet), var(--lc-violet))",
                                  color: hasFile ? undefined: "var(--lc-surface)"
                                }}
                              >
                                {isUploading ? "Subiendo..." : hasFile ? "🔄 Reemplazar" : "📤 Subir PDF"}
                                <input
                                  type="file"
                                  accept=".pdf,image/*,.doc,.docx"
                                  style={{ display: "none" }}
                                  disabled={isUploading}
                                  onChange={(e) => handleFileUpload(doc.id, "Ingreso", e)}
                                />
                              </label>
                            ) : null}

                            {hasFile && existing && (
                              <button
                                type="button"
                                className="btn ghost compact btn-outline danger"
                                title="Quitar archivo"
                                onClick={() => handleDeleteDoc(existing)}
                              >
                                🗑️
                              </button>
                            )}
                          </div>
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          </div>

          {/* Subcategoría: Documentación de Egreso */}
          <div className="card pad stack alert" style={{ gap: 16, borderLeft: "5px solid var(--lc-danger)" }}>
            <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center" }}>
              <div>
                <h2 style={{ margin: 0 }}>🧾 Subcategoría: Documentación de Egreso / Desvinculación</h2>
                <p className="muted t-small" style={{ margin: "4px 0 0 0" }}>
                  Comprobantes finales firmados, certificados de trabajo (Art. 80 LCT) y constancias de baja
                </p>
              </div>
              <span className="badge primary t-small" style={{ padding: "6px 12px" }}>
                {egresoPresented} / {EGRESO_DOC_TYPES.length} PDF Adjuntos
              </span>
            </div>

            <div className="table-wrap">
              <table className="table">
                <thead>
                  <tr>
                    <th style={{ width: 260 }}>Documento de Desvinculación</th>
                    <th>Detalle Legal & Archivo</th>
                    <th className="t-center" style={{ width: 110 }}>Estado</th>
                    <th className="t-right" style={{ width: 230 }}>Gestión Documental</th>
                  </tr>
                </thead>
                <tbody>
                  {EGRESO_DOC_TYPES.map((doc) => {
                    const existing = docMap.get(doc.id);
                    const hasFile = Boolean(existing?.fileUrl);
                    const isPresented = existing?.status === "Presentado" || hasFile;
                    const isUploading = uploadingDocType === doc.id;

                    return (
                      <tr key={doc.id}>
                        <td>
                          <strong className="t-danger">{doc.label}</strong>
                          <div className="muted t-small" style={{ marginTop: 2 }}>{doc.description}</div>
                        </td>
                        <td>
                          {hasFile ? (
                            <div style={{ display: "flex", alignItems: "center", gap: 6 }}>
                              <span>📑</span>
                              <div>
                                <strong className="t-small" style={{ display: "block" }}>
                                  {existing?.fileName || `${doc.id}.pdf`}
                                </strong>
                                <span className="muted t-small">
                                  Subido: {existing?.uploadedAtUtc ? new Date(existing.uploadedAtUtc).toLocaleDateString("es-AR") : "Reciente"}
                                </span>
                              </div>
                            </div>
                          ) : (
                            <span className="muted t-small" style={{ fontStyle: "italic" }}>
                              Sin archivo PDF adjunto
                            </span>
                          )}
                        </td>
                        <td className="t-center">
                          <span className={`badge ${isPresented ? "ok" : "ghost"}`} style={{ fontSize: "0.72rem" }}>
                            {isPresented ? "✓ Completado" : "Pendiente"}
                          </span>
                        </td>
                        <td className="t-right">
                          <div className="row" style={{ justifyContent: "flex-end", gap: 6 }}>
                            {hasFile && existing && (
                              <>
                                <button
                                  type="button"
                                  className="btn ghost compact"
                                  title="Ver documento en nueva pestaña"
                                  onClick={() => handleViewDoc(existing)}
                                >
                                  👁️ Ver
                                </button>
                                <button
                                  type="button"
                                  className="btn ghost compact"
                                  title="Descargar archivo PDF"
                                  onClick={() => handleDownloadDoc(existing)}
                                >
                                  ⬇️ Descargar
                                </button>
                              </>
                            )}

                            {isEditing ? (
                              <label
                                className={`btn compact ${hasFile ? "btn-outline" : ""}`}
                                style={{
                                  fontSize: "0.75rem",
                                  padding: "4px 10px",
                                  cursor: "pointer",
                                  background: hasFile ? undefined: "linear-gradient(135deg, var(--lc-danger), var(--lc-danger))",
                                  color: hasFile ? undefined: "var(--lc-surface)"
                                }}
                              >
                                {isUploading ? "Subiendo..." : hasFile ? "🔄 Reemplazar" : "📤 Subir PDF"}
                                <input
                                  type="file"
                                  accept=".pdf,image/*,.doc,.docx"
                                  style={{ display: "none" }}
                                  disabled={isUploading}
                                  onChange={(e) => handleFileUpload(doc.id, "Egreso", e)}
                                />
                              </label>
                            ) : null}

                            {hasFile && existing && (
                              <button
                                type="button"
                                className="btn ghost compact btn-outline danger"
                                title="Quitar archivo"
                                onClick={() => handleDeleteDoc(existing)}
                              >
                                🗑️
                              </button>
                            )}
                          </div>
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          </div>
        </div>
      )}

      {/* TAB 5: EPP */}
      {activeTab === "epp" && (
        <div className="card pad stack" style={{ gap: 20, borderLeft: "5px solid var(--lc-accent)" }}>
          <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center" }}>
            <div>
              <h2 style={{ margin: 0 }}>🛡️ Elementos de Protección Personal (EPP)</h2>
              <p className="muted t-small" style={{ margin: "4px 0 0 0" }}>
                Historial de indumentaria y elementos de seguridad entregados bajo firma
              </p>
            </div>
            {isEditing && (
              <button type="button" className="btn" onClick={() => setShowAddEppModal(true)}>
                + Registrar Entrega de EPP
              </button>
            )}
          </div>

          <div className="table-wrap">
            <table className="table">
              <thead>
                <tr>
                  <th>Elemento / Indumentaria</th>
                  <th>Marca / Modelo</th>
                  <th>Certificado IRAM / Sello</th>
                  <th className="t-center" style={{ width: 80 }}>Cantidad</th>
                  <th className="t-center" style={{ width: 140 }}>Fecha Entrega</th>
                </tr>
              </thead>
              <tbody>
                {eppList.length === 0 ? (
                  <tr>
                    <td colSpan={5} className="muted t-center">
                      No hay registros de entrega de EPP para este colaborador.
                    </td>
                  </tr>
                ) : (
                  eppList.map((epp) => (
                    <tr key={epp.id}>
                      <td><strong>{epp.itemName}</strong></td>
                      <td>{epp.brandModel || "—"}</td>
                      <td>{epp.certificateNumber || "—"}</td>
                      <td className="t-center t-strong">{epp.quantity}</td>
                      <td className="muted t-center">
                        {new Date(epp.deliveryDateUtc).toLocaleDateString("es-AR")}
                      </td>
                    </tr>
                  ))
                )}
              </tbody>
            </table>
          </div>
        </div>
      )}

      {/* Modal: Agregar Entrega de EPP */}
      {showAddEppModal && (
        <div className="modal-backdrop" onClick={() => setShowAddEppModal(false)}>
          <div className="modal-card" style={{ maxWidth: 520 }} onClick={(e) => e.stopPropagation()}>
            <div className="section-head">
              <div>
                <span className="eyebrow">SEGURIDAD & HIGIENE</span>
                <h2>🛡️ Registrar Entrega de EPP</h2>
              </div>
              <button type="button" className="icon-button" onClick={() => setShowAddEppModal(false)}>
                ×
              </button>
            </div>

            <form onSubmit={handleAddEpp} className="stack" style={{ gap: 14, marginTop: 12 }}>
              <label>
                Elemento / Equipo de Seguridad *
                <input required value={newEppItem} onChange={(e) => setNewEppItem(e.target.value)} placeholder="Ej: Calzado de seguridad con puntera de acero" />
              </label>

              <div className="grid-2">
                <label>
                  Marca / Modelo
                  <input value={newEppBrand} onChange={(e) => setNewEppBrand(e.target.value)} placeholder="Ej: Funcional Trekking" />
                </label>
                <label>
                  N° Certificado IRAM / Sello
                  <input value={newEppCert} onChange={(e) => setNewEppCert(e.target.value)} placeholder="Ej: IRAM 3610 / Sello S" />
                </label>
              </div>

              <label>
                Cantidad *
                <input type="number" min="1" step="1" required value={newEppQty} onChange={(e) => setNewEppQty(Number(e.target.value))} />
              </label>

              <div className="toolbar" style={{ justifyContent: "flex-end", marginTop: 8 }}>
                <button type="button" className="btn btn-outline" onClick={() => setShowAddEppModal(false)}>
                  Cancelar
                </button>
                <button className="btn">Guardar Registro</button>
              </div>
            </form>
          </div>
        </div>
      )}
    </div>
  );
}
