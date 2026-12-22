using System.Linq.Expressions;
using MarketFlow.Application.Interfaces;
namespace MarketFlow.Application.Specifications;

public class BaseSpecification<T>(Expression<Func<T, bool>>? criteria) : ISpecification<T>
{
    protected BaseSpecification() : this(null) { }
    public Expression<Func<T, bool>>? Criteria => criteria;

    public Expression<Func<T, object>>? OrderBy { get; private set; }

    public Expression<Func<T, object>>? OrderByDescending { get; private set; }

    public bool IsDistinct { get; private set; }

    public int Take { get; private set; }

    public int Skip { get; private set; }

    public bool IsPagingEnabled { get; private set; }

    public IQueryable<T> ApplyCriteria(IQueryable<T> query)
    {
        var criteriaExpression = Criteria;
        if (criteriaExpression != null)
        {
            query = query.Where(criteriaExpression);
        }
        return query;
    }

    protected void AddOrderBy(Expression<Func<T, object>> orderByExpresstion)
    {
        OrderBy = orderByExpresstion;
    }


    protected void AddOrderByDecsending(Expression<Func<T, object>> orderByDescExpresstion)
    {
        OrderByDescending = orderByDescExpresstion;
    }

    protected void ApplyDistinct()
    {
        IsDistinct = true;
    }

    protected void ApplyPaging(int skip, int take)
    {
        Skip = skip;
        Take = take;
        IsPagingEnabled = true;
    }

}

public class BaseSpecification<T, TResult>(Expression<Func<T, bool>>? criteria) :
    BaseSpecification<T>(criteria),
    ISpecification<T, TResult>
{
    protected BaseSpecification() : this(null) { }

    public Expression<Func<T, TResult>>? Select { get; private set; }


    protected void AddSelect(Expression<Func<T, TResult>> selectExpression)
    {
        Select = selectExpression;
    }
}
