using Microsoft.AspNetCore.Routing;

namespace Kian.Learning.Business;

/// <summary>Single route inventory shared by combined and standalone LMS hosts.</summary>
public static class LearningAcademicEndpoints
{
    public static void Map(RouteGroupBuilder group)
    {
        LearningCourseEndpoints.Map(group);
        LearningEnrollmentEndpoints.Map(group);
        LearningProgressWriteEndpoints.Map(group);
        LearningCourseManagement.Map(group);
        LearningPathEndpoints.Map(group);
        LearningAnalytics.Map(group);
        LearningCertificates.Map(group);
        LearningAssessmentEndpoints.Map(group);
        LearningCommerceEndpoints.Map(group);
        ClassroomEndpoints.Map(group);
        LearningInteractiveEndpoints.Map(group);
    }
}
